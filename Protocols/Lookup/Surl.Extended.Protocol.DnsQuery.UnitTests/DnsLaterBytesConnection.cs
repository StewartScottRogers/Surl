using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// A plaintext client a test feeds while the server runs: <see cref="Send"/> hands over the next
/// bytes, <see cref="HalfClose"/> ends them, and every byte written is kept in
/// <see cref="WrittenBytes"/>.
/// </summary>
internal sealed class DnsLaterBytesConnection : IConnection
{
    private readonly Channel<byte[]> inbound = Channel.CreateUnbounded<byte[]>();
    private readonly MemoryStream written = new();
    private readonly Lock gate = new();
    private byte[] pending = [];

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 443);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 50000);

    public TlsSession? TlsSession => null;

    public byte[] WrittenBytes
    {
        get
        {
            lock (gate)
            {
                return written.ToArray();
            }
        }
    }

    public void Send(byte[] bytes) => inbound.Writer.TryWrite(bytes);

    public void HalfClose() => inbound.Writer.TryComplete();

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (pending.Length == 0)
        {
            if (!await inbound.Reader.WaitToReadAsync(cancellationToken))
            {
                return 0;
            }

            pending = await inbound.Reader.ReadAsync(cancellationToken);
        }

        var count = Math.Min(pending.Length, buffer.Length);
        pending.AsSpan(0, count).CopyTo(buffer.Span);
        pending = pending[count..];

        return count;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            written.Write(bytes.Span);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort() => HalfClose();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("The client speaks plaintext.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
