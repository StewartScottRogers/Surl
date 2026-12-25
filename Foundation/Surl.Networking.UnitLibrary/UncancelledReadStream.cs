namespace Surl.Networking;

/// <summary>
/// Reads a stream that .NET does not say may be read again after a cancelled read, without ever
/// cancelling one of its reads: cancelling a <see cref="ReadAsync(Memory{byte}, CancellationToken)"/>
/// ends only the caller's wait, the read underneath goes on, and the next call gets its bytes
/// (BL-3011, BL-3012).
/// </summary>
/// <remarks>
/// It reads an <see cref="System.Net.Security.SslStream"/> or a named pipe instance, whose own stream
/// conformance tests in .NET declare them unusable after a cancelled read
/// (<c>UsableAfterCanceledReads</c> is <see langword="false"/>), while Surl's servers stop waiting for
/// a client and then read and discard what it still sends. Writes, flushes and disposal go straight
/// to the stream; disposing a pipe whose read is unfinished still ends the client's stream. It is not
/// safe for concurrent reads.
/// </remarks>
/// <param name="inner">The stream to read and write, which this stream disposes.</param>
internal sealed class UncancelledReadStream(Stream inner) : Stream
{
    // The most plaintext one TLS record carries (RFC 8446, section 5.1); a pipe read is capped alike.
    private const int MaxReadBytes = 16 * 1024;

    // One read at a time fills it, and only once every byte of the read before it is handed out.
    private readonly byte[] received = new byte[MaxReadBytes];
    private ReadOnlyMemory<byte> unserved;

    /// <summary>The stream this one reads and writes.</summary>
    public Stream Inner => inner;

    /// <summary>
    /// The read of <see cref="Inner"/> whose bytes no caller has had, finished or not, giving 0
    /// when the peer half-closed; <see langword="null"/> when there is none. While there is one,
    /// nothing else may read what <see cref="Inner"/> reads from without first waiting for it.
    /// </summary>
    public Task<int>? UnfinishedRead { get; private set; }

    /// <inheritdoc/>
    public override bool CanRead => inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => inner.CanWrite;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>
    /// <paramref name="stream"/> itself, unless it is an <see cref="System.Net.Security.SslStream"/>,
    /// which is read through an <see cref="UncancelledReadStream"/>. Surl's own TLS streams keep
    /// their place in a cancelled read themselves.
    /// </summary>
    /// <param name="stream">A stream a TLS handshake returned.</param>
    /// <returns>The stream to read and write.</returns>
    public static Stream Around(Stream stream) =>
        stream is System.Net.Security.SslStream ? new UncancelledReadStream(stream) : stream;

    /// <inheritdoc/>
    /// <remarks>
    /// An empty <paramref name="buffer"/> waits until there is a byte, or the peer half-closed, and
    /// returns 0, keeping that byte for the next call.
    /// </remarks>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (unserved.IsEmpty)
        {
            UnfinishedRead ??= inner
                .ReadAsync(received.AsMemory(0, Math.Clamp(buffer.Length, 1, MaxReadBytes)), CancellationToken.None)
                .AsTask();

            // A faulted read stays, so every later call throws its exception again.
            var count = await UnfinishedRead.WaitAsync(cancellationToken);

            UnfinishedRead = null;
            unserved = received.AsMemory(0, count);
        }

        return Serve(buffer.Span);
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">A read is unfinished, which only an asynchronous read can take.</exception>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);

        if (!unserved.IsEmpty)
        {
            return Serve(buffer.AsSpan(offset, count));
        }

        return UnfinishedRead is null
            ? inner.Read(buffer, offset, count)
            : throw new NotSupportedException("A read is still unfinished; only an asynchronous read can take it.");
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        inner.WriteAsync(buffer, cancellationToken);

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        inner.WriteAsync(buffer, offset, count, cancellationToken);

    /// <inheritdoc/>
    public override void Flush() => inner.Flush();

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override ValueTask DisposeAsync() => inner.DisposeAsync();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }
    }

    private int Serve(Span<byte> destination)
    {
        var served = Math.Min(destination.Length, unserved.Length);

        unserved.Span[..served].CopyTo(destination);
        unserved = unserved[served..];

        return served;
    }
}
