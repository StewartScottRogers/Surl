using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// Reads one connection's lines and data blocks, in order and however their bytes are split
/// across reads (ADR-0234 decision 2). <see cref="MemcachedCommandLine"/> reads what a line says.
/// </summary>
/// <remarks>
/// A line may hold <c>--max-line</c> bytes, its ending included, and 0 is no bound beyond what one
/// array holds. A retrieval line may hold the larger of that and
/// <see cref="LongRetrievalLineByteCount"/> while <see cref="AllowsLongRetrievalLines"/> is set.
/// </remarks>
public sealed class MemcachedCommandReader
{
    /// <summary>The least a retrieval line may hold once no login is needed or one was made: 1 MiB.</summary>
    public const int LongRetrievalLineByteCount = 1048576;

    private const int InitialBufferSize = 16384;

    private readonly IConnection connection;
    private readonly int maxLineByteCount;
    private byte[] buffer = new byte[InitialBufferSize];
    private int start;
    private int end;

    /// <summary>Creates a reader of <paramref name="connection"/>.</summary>
    /// <param name="connection">The connection read from.</param>
    /// <param name="limits">The exchange's limits; <see cref="ExchangeLimits.MaxLineBytes"/> bounds a line.</param>
    public MemcachedCommandReader(IConnection connection, ExchangeLimits limits)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(limits);
        this.connection = connection;
        maxLineByteCount = limits.MaxLineBytes == 0 ? Array.MaxLength : (int)Math.Min(limits.MaxLineBytes, Array.MaxLength);
    }

    /// <summary>
    /// Whether a line starting <c>get </c>, <c>gets </c>, <c>gat </c> or <c>gats </c> gets the long
    /// bound. The server sets it once no login is needed or one was made.
    /// </summary>
    public bool AllowsLongRetrievalLines { get; set; }

    /// <summary>Waits until a byte of the next command has arrived.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns><see langword="false"/> when the client closed its side first.</returns>
    public ValueTask<bool> WaitForCommandStartAsync(CancellationToken cancellationToken) => TryBufferAsync(1, cancellationToken);

    /// <summary>Reads up to the next line feed.</summary>
    /// <param name="cancellationToken">Ends the read.</param>
    /// <returns>The line, or why there is none.</returns>
    public async ValueTask<MemcachedLineReadOutcome> ReadLineAsync(CancellationToken cancellationToken)
    {
        var searched = 0;

        while (true)
        {
            var lineFeed = Array.IndexOf(buffer, (byte)'\n', start + searched, end - start - searched);
            // With the LF, or the least it can be while the LF has not arrived.
            var length = (lineFeed < 0 ? end : lineFeed) - start + 1;

            if (length > BoundFor(buffer.AsSpan(start, end - start)))
            {
                return new(MemcachedLineReadKind.LineTooLong, default);
            }

            if (lineFeed >= 0)
            {
                return TakeLine(lineFeed);
            }

            searched = end - start;

            if (!await TryBufferAsync(searched + 1, cancellationToken))
            {
                return new(MemcachedLineReadKind.ConnectionClosed, default);
            }
        }
    }

    /// <summary>Reads a data block of <paramref name="byteCount"/> bytes and the two bytes after it.</summary>
    /// <param name="byteCount">The declared length; the caller has checked it against its limit.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    /// <returns>The bytes, or why there are none.</returns>
    public async ValueTask<MemcachedDataBlockReadOutcome> ReadDataBlockAsync(int byteCount, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(byteCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(byteCount, Array.MaxLength - 2);

        if (!await TryBufferAsync(byteCount + 2, cancellationToken))
        {
            return new(MemcachedDataBlockReadKind.ConnectionClosed, default);
        }

        var block = buffer.AsSpan(start, byteCount + 2);
        start += byteCount + 2;

        return block.EndsWith("\r\n"u8)
            ? new(MemcachedDataBlockReadKind.Data, block[..byteCount].ToArray())
            : new(MemcachedDataBlockReadKind.Unterminated, default);
    }

    /// <summary>
    /// Reads a data block of <paramref name="byteCount"/> bytes and the two bytes after it, and drops
    /// them unchecked, without holding them.
    /// </summary>
    /// <param name="byteCount">The declared length.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    /// <returns><see langword="false"/> when the client closed its side first.</returns>
    public async ValueTask<bool> DiscardDataBlockAsync(int byteCount, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(byteCount);
        var remaining = byteCount + 2L;

        while (remaining > 0)
        {
            if (!await TryBufferAsync(1, cancellationToken))
            {
                return false;
            }

            var taken = (int)Math.Min(remaining, end - start);
            start += taken;
            remaining -= taken;
        }

        return true;
    }

    private int BoundFor(ReadOnlySpan<byte> lineStart) =>
        AllowsLongRetrievalLines && MayBeRetrieval(lineStart)
            ? Math.Max(maxLineByteCount, LongRetrievalLineByteCount)
            : maxLineByteCount;

    // A line not yet long enough to tell is given the benefit of the doubt.
    private static bool MayBeRetrieval(ReadOnlySpan<byte> lineStart) =>
        MayStartWith(lineStart, "get "u8) || MayStartWith(lineStart, "gets "u8)
        || MayStartWith(lineStart, "gat "u8) || MayStartWith(lineStart, "gats "u8);

    private static bool MayStartWith(ReadOnlySpan<byte> lineStart, ReadOnlySpan<byte> prefix)
    {
        var compared = Math.Min(lineStart.Length, prefix.Length);
        return lineStart[..compared].SequenceEqual(prefix[..compared]);
    }

    private MemcachedLineReadOutcome TakeLine(int lineFeed)
    {
        var line = buffer.AsSpan(start, lineFeed - start);
        line = line.EndsWith("\r"u8) ? line[..^1] : line;
        start = lineFeed + 1;
        return new(MemcachedLineReadKind.Line, line.ToArray());
    }

    /// <summary>Reads until at least <paramref name="count"/> unread bytes are buffered.</summary>
    private async ValueTask<bool> TryBufferAsync(int count, CancellationToken cancellationToken)
    {
        while (end - start < count)
        {
            MakeRoom();
            var read = await connection.ReadAsync(buffer.AsMemory(end), cancellationToken);

            if (read == 0)
            {
                return false;
            }

            end += read;
        }

        return true;
    }

    private void MakeRoom()
    {
        if (start > 0)
        {
            Buffer.BlockCopy(buffer, start, buffer, 0, end - start);
            end -= start;
            start = 0;
        }

        // Doubles, and only when full of unread bytes: a declared length allocates nothing before its
        // bytes arrive, and a long line is not copied once for every read.
        if (end == buffer.Length)
        {
            Array.Resize(ref buffer, (int)Math.Min(2L * buffer.Length, Array.MaxLength));
        }
    }
}
