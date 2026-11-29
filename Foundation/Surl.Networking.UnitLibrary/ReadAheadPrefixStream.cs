namespace Surl.Networking;

/// <summary>
/// Reads the bytes a <see cref="StreamConnection"/> already read ahead off its transport, then the
/// bytes of a transport read it started and has not taken, if any, then the transport's own bytes,
/// and writes straight to the transport, so a TLS handshake started after a peek or a peer-close
/// watch still sees every byte the client sent, in order (ADR-0113, decision 6; ADR-0141, amendment 2).
/// </summary>
/// <remarks>
/// The transport is not read while the untaken read is outstanding. Cancelling a
/// <see cref="ReadAsync(Memory{byte}, CancellationToken)"/> that waits for that read loses nothing:
/// the read goes on and a later call gets its bytes. When it ends with no bytes, every later
/// asynchronous read returns 0; when it fails, every later asynchronous read throws its exception.
/// While it is untaken, a synchronous read past the read-ahead bytes throws
/// <see cref="NotSupportedException"/>. Disposing this stream leaves the transport open; the
/// connection owns and disposes the transport.
/// </remarks>
/// <param name="readAheadBytes">The bytes the connection read ahead and has not handed out, in order.</param>
/// <param name="untakenRead">
/// The connection's transport read whose bytes follow <paramref name="readAheadBytes"/>, finished
/// or not, giving no bytes when the peer half-closed; <see langword="null"/> when there is none.
/// </param>
/// <param name="transport">The stream the bytes were read from, which carries everything after them.</param>
internal sealed class ReadAheadPrefixStream(
    byte[] readAheadBytes, Task<ReadOnlyMemory<byte>>? untakenRead, Stream transport) : Stream
{
    private ReadOnlyMemory<byte> unserved = readAheadBytes;
    private Task<ReadOnlyMemory<byte>>? remainingUntakenRead = untakenRead;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);

        if (!unserved.IsEmpty)
        {
            return Serve(buffer.AsSpan(offset, count));
        }

        return remainingUntakenRead is null
            ? transport.Read(buffer, offset, count)
            : throw new NotSupportedException("A transport read is still untaken; only an asynchronous read can take it.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// An empty <paramref name="buffer"/> returns 0 at once while bytes already read are unserved,
    /// because a zero-length read means "wait until data is available".
    /// </remarks>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (unserved.IsEmpty && remainingUntakenRead is not null)
        {
            unserved = await remainingUntakenRead.WaitAsync(cancellationToken);

            if (unserved.IsEmpty)
            {
                // The peer half-closed; the read stays, so every later read says the same.
                return 0;
            }

            remainingUntakenRead = null;
        }

        return unserved.IsEmpty ? await transport.ReadAsync(buffer, cancellationToken) : Serve(buffer.Span);
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => transport.Write(buffer, offset, count);

    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        transport.WriteAsync(buffer, cancellationToken);

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        transport.WriteAsync(buffer, offset, count, cancellationToken);

    /// <inheritdoc/>
    public override void Flush() => transport.Flush();

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) => transport.FlushAsync(cancellationToken);

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    private int Serve(Span<byte> destination)
    {
        var served = Math.Min(destination.Length, unserved.Length);

        unserved.Span[..served].CopyTo(destination);
        unserved = unserved[served..];

        return served;
    }
}
