using System.Net;
using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Pop3;

/// <summary>
/// An <see cref="IConnection"/> over an <see cref="InMemoryConnection"/> whose client's bytes
/// the test sends while the server runs:
/// a read waits until <see cref="Send"/> gives it some.
/// </summary>
internal sealed class ClientDrivenConnection : IConnection
{
    private readonly InMemoryConnection inner = new([]);
    private readonly Channel<byte[]> fromClient = Channel.CreateUnbounded<byte[]>();

    public byte[] WrittenBytes => inner.WrittenBytes;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    /// <summary>
    /// Sends <paramref name="text"/> as the client's next read, which the server's buffer must
    /// hold whole.
    /// </summary>
    public void Send(string text) => Assert.IsTrue(fromClient.Writer.TryWrite(Encoding.ASCII.GetBytes(text)));

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var bytes = await fromClient.Reader.ReadAsync(cancellationToken);
        bytes.CopyTo(buffer);
        return bytes.Length;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => inner.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
