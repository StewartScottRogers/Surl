using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats;

/// <summary>
/// Reads the client's control lines (ADR-0113 decision 0): each ends with CR LF or a bare LF,
/// however its bytes are split across reads, and none may be longer than the line limit, its
/// ending included.
/// </summary>
/// <param name="connection">The connection read from.</param>
/// <param name="progress">Where the connection stands with what its client has sent: caught up while a
/// read has to wait for the client, handling as soon as one returns (ADR-0100 decision 3.11).</param>
/// <param name="maxLineBytes">The longest line, its ending included (<c>--max-line</c>); 0 is no
/// limit (ADR-0006 section 1), leaving only what one array holds.</param>
internal sealed class NatsControlLineReader(IConnection connection, long maxLineBytes, PublishingConnectionProgress progress)
{
    private const int InitialBufferBytes = 4096;

    // Never above Array.MaxLength, so a line is refused before the buffer would have to outgrow it.
    private readonly long lineLimit = maxLineBytes == 0 ? Array.MaxLength : Math.Min(maxLineBytes, Array.MaxLength);

    private byte[] buffer = new byte[InitialBufferBytes];
    private int start;
    private int end;

    // How many bytes from start are already known to hold no line feed.
    private int searched;

    /// <summary>
    /// Reads the next line, without its ending; null once the client has closed its side (a
    /// part line it left is dropped).
    /// </summary>
    /// <exception cref="NatsProtocolViolationException">The line is over the limit.</exception>
    public async ValueTask<byte[]?> ReadLineAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = TryTakeLine();
            if (line is not null)
            {
                return line;
            }

            if (!await FillAsync(cancellationToken))
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Reads a payload of <paramref name="count"/> bytes, CR LF inside it included, and the CR LF
    /// that must follow it (ADR-0113 decision 0); null once the client has closed its side first.
    /// </summary>
    /// <exception cref="NatsProtocolViolationException">The payload is not followed by CR LF:
    /// <c>'Parser Error'</c>.</exception>
    public async ValueTask<byte[]?> ReadPayloadAsync(int count, CancellationToken cancellationToken)
    {
        while (end - start < count + 2)
        {
            if (!await FillAsync(cancellationToken))
            {
                return null;
            }
        }

        if (buffer[start + count] != '\r' || buffer[start + count + 1] != '\n')
        {
            throw new NatsProtocolViolationException(NatsErrors.ParserError, "A payload was not followed by CR LF");
        }

        var payload = buffer.AsSpan(start, count).ToArray();
        start += count + 2;
        searched = 0;
        return payload;
    }

    private byte[]? TryTakeLine()
    {
        var pending = buffer.AsSpan(start, end - start);
        var found = pending[searched..].IndexOf((byte)'\n');
        if (found < 0)
        {
            searched = pending.Length;
            // Without its line feed yet, the line is already at least one byte longer than this.
            ThrowIfOverLimit(pending.Length + 1);
            return null;
        }

        var lineFeed = searched + found;
        ThrowIfOverLimit(lineFeed + 1);
        start += lineFeed + 1;
        searched = 0;
        var content = pending[..lineFeed];
        return (content.EndsWith((byte)'\r') ? content[..^1] : content).ToArray();
    }

    private void ThrowIfOverLimit(long lineBytes)
    {
        if (lineBytes > lineLimit)
        {
            throw new NatsProtocolViolationException(
                NatsErrors.MaximumControlLineExceeded,
                $"A control line was longer than {lineLimit} bytes");
        }
    }

    /// <summary>The size a full buffer of <paramref name="bufferBytes"/> grows to: twice it, but no
    /// more than one array holds.</summary>
    internal static int GrownBufferBytes(int bufferBytes) => (int)Math.Min(bufferBytes * 2L, Array.MaxLength);

    private async ValueTask<bool> FillAsync(CancellationToken cancellationToken)
    {
        if (start > 0)
        {
            Array.Copy(buffer, start, buffer, 0, end - start);
            end -= start;
            start = 0;
        }

        if (end == buffer.Length)
        {
            Array.Resize(ref buffer, GrownBufferBytes(buffer.Length));
        }

        var read = await progress.CountAsCaughtUpWhileAsync(connection.ReadAsync(buffer.AsMemory(end), cancellationToken));
        end += read;
        return read > 0;
    }
}
