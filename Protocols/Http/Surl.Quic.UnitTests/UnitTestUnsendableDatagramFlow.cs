using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Quic;

/// <summary>A flow that passes everything to the flow it wraps until a test sets <see cref="SendFailure"/>, which every later send throws.</summary>
internal sealed class UnitTestUnsendableDatagramFlow(IDatagramFlow inner) : IDatagramFlow
{
    public Exception? SendFailure { get; set; }

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public ReadOnlyMemory<byte> FirstDatagram => inner.FirstDatagram;

    public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken) => inner.ReceiveAsync(cancellationToken);

    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) =>
        SendFailure is { } failure ? throw failure : inner.SendAsync(datagram, cancellationToken);

    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => inner.MoveToNewLocalPortAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
