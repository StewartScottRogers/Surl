namespace Surl.TunnelIp;

/// <summary>
/// A tunnel TCP connection's own bytes as a duplex <see cref="Stream"/>, which the TLS upgrader reads the client's records from and
/// writes the server's records to. Only the asynchronous reads and writes exist; disposing it leaves the connection to its owner.
/// </summary>
internal sealed class TcpConnectionStream(TcpConnection connection) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Reads what is queued. A zero-length read, which an <c>SslStream</c> starts with, waits until a read would not wait and returns 0, as a socket's does.</summary>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!buffer.IsEmpty)
        {
            return await connection.ReadRawAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        await connection.WaitUntilReadableAsync(cancellationToken).ConfigureAwait(false);

        return 0;
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        connection.WriteRawAsync(buffer, cancellationToken);

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Read the tunnel connection asynchronously.");

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("Write the tunnel connection asynchronously.");

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
