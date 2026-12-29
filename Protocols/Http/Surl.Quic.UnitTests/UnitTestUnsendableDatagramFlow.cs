using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Quic;

/// <summary>A flow that passes everything to the flow it wraps until a test sets <see cref="SendFailure"/>, which every later send throws.</summary>
internal sealed class UnitTestUnsendableDatagramFlow(IDatagramFlow inner) : IDatagramFlow
{
    private volatile Task<ReadOnlyMemory<byte>>? lastReceive;

    public Exception? SendFailure { get; set; }

    /// <summary>
    /// Whether the server waits for a datagram the client has not sent: it has then answered every one
    /// that came, so the next send is not an answer to one of those.
    /// </summary>
    public bool IsWaitingForTheClient => lastReceive is { IsCompleted: false };

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public ReadOnlyMemory<byte> FirstDatagram => inner.FirstDatagram;

    public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken)
    {
        var receive = inner.ReceiveAsync(cancellationToken).AsTask();
        lastReceive = receive;
        return new ValueTask<ReadOnlyMemory<byte>>(receive);
    }

    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) =>
        SendFailure is { } failure ? throw failure : inner.SendAsync(datagram, cancellationToken);

    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => inner.MoveToNewLocalPortAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
