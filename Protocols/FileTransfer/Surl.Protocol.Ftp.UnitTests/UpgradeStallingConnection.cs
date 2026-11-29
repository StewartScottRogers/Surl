using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ftp;

/// <summary>
/// An <see cref="InMemoryConnection"/> whose client stalls the TLS handshake: an upgrade waits
/// until the test calls <see cref="CompleteUpgrade"/> or it is cancelled. Once its inbound bytes
/// are read, a read waits too, unless <c>peerHalfClosesWhenExhausted</c> says otherwise. From the
/// upgrade call until the handshake completes - for good when the upgrade is cancelled - every
/// read, write and completion of writes throws <see cref="IOException"/>, as on the production
/// <c>StreamConnection</c>.
/// </summary>
internal sealed class UpgradeStallingConnection(
    IEnumerable<ReadOnlyMemory<byte>> inboundChunks,
    TlsSession? initialTlsSession = null,
    bool peerHalfClosesWhenExhausted = false) : IConnection
{
    private readonly InMemoryConnection inner = new(
        inboundChunks, peerHalfClosesWhenExhausted: peerHalfClosesWhenExhausted, initialTlsSession: initialTlsSession);

    private readonly TaskCompletionSource upgradeStalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource upgradeCompleted = new();
    private bool upgradeUnfinished;

    /// <summary>Completes when the upgrade starts to wait.</summary>
    public Task UpgradeStalled => upgradeStalled.Task;

    public byte[] WrittenBytes => inner.WrittenBytes;

    public bool WritesCompleted => inner.WritesCompleted;

    public bool Aborted => inner.Aborted;

    public bool Disposed => inner.Disposed;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public TlsSession? TlsSession => inner.TlsSession;

    /// <summary>Lets the waiting upgrade finish its handshake.</summary>
    public void CompleteUpgrade() => upgradeCompleted.SetResult();

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ThrowIfTheHandshakeIsUnfinished();
        return inner.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        ThrowIfTheHandshakeIsUnfinished();
        return inner.WriteAsync(bytes, cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        ThrowIfTheHandshakeIsUnfinished();
        return inner.CompleteWritesAsync(cancellationToken);
    }

    public void Abort() => inner.Abort();

    public async ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
    {
        upgradeUnfinished = true;
        upgradeStalled.TrySetResult();
        await upgradeCompleted.Task.WaitAsync(cancellationToken);
        var session = await inner.UpgradeToTlsAsync(cancellationToken);
        upgradeUnfinished = false;

        return session;
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private void ThrowIfTheHandshakeIsUnfinished()
    {
        if (upgradeUnfinished)
        {
            throw new IOException("The TLS handshake did not finish; the connection is unusable.");
        }
    }
}
