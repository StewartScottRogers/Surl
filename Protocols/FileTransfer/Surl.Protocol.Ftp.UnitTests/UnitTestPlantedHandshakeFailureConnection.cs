using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ftp;

/// <summary>A data connection whose TLS upgrade throws the given exception.</summary>
internal sealed class UnitTestPlantedHandshakeFailureConnection(TlsHandshakeException failure) : IConnection
{
    public InMemoryConnection Written { get; } = new([]);

    public EndPoint LocalEndPoint => Written.LocalEndPoint;

    public EndPoint RemoteEndPoint => Written.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        Written.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        Written.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => Written.CompleteWritesAsync(cancellationToken);

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => ValueTask.FromException<TlsSession>(failure);

    public void Abort() => Written.Abort();

    public ValueTask DisposeAsync() => Written.DisposeAsync();
}
