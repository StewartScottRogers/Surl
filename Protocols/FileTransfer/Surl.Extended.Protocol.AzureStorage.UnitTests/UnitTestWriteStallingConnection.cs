using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>
/// An <see cref="InMemoryConnection"/> whose client reads nothing: every write waits until it is
/// cancelled, as a write to a full socket buffer does.
/// </summary>
/// <param name="inner">The connection whose chunks are replayed.</param>
internal sealed class UnitTestWriteStallingConnection(InMemoryConnection inner) : IConnection
{
    private readonly TaskCompletionSource writeStalled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Completes when the first write starts to wait.
    /// </summary>
    public Task WriteStalled => writeStalled.Task;

    public bool Aborted => inner.Aborted;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        writeStalled.TrySetResult();
        await Task.Delay(Timeout.Infinite, cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

    public void Abort() => inner.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
