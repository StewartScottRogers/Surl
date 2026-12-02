using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A <see cref="Mqtt5TestPipeConnection"/> on which each write of a <c>PUBLISH</c> waits until the
/// test releases it, and the write of a <c>SUBACK</c> too when it is told to hold that: a test
/// chooses what the broker is writing when something else happens. Every other write goes to the
/// pipe at once. It opens nothing.
/// </summary>
/// <param name="holdsSuback">Whether a <c>SUBACK</c> waits for <see cref="ReleaseSuback"/>.</param>
/// <param name="publishIgnoresCancellation">Whether a held <c>PUBLISH</c> stays held when its write is cancelled.</param>
internal sealed class Mqtt5HeldPublishConnection(bool holdsSuback = false, bool publishIgnoresCancellation = false) : IConnection
{
    private const int PublishType = 3;
    private const int SubscribeAcknowledgementType = 9;

    private readonly SemaphoreSlim publishReleases = new(0);
    private readonly SemaphoreSlim publishStarts = new(0);
    private readonly TaskCompletionSource subackReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource subackStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Waits for the next write of a <c>PUBLISH</c> not yet waited for to start.</summary>
    /// <returns>A task that completes once it has.</returns>
    public Task NextPublishWriteAsync(CancellationToken cancellationToken) =>
        publishStarts.WaitAsync(cancellationToken).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

    /// <summary>Completes once a held <c>SUBACK</c> write has started.</summary>
    public Task SubackStarted => subackStarted.Task;

    /// <summary>The client's side: what it sends and what it has been sent.</summary>
    public Mqtt5TestPipeConnection Client { get; } = new();

    public EndPoint LocalEndPoint => Client.LocalEndPoint;

    public EndPoint RemoteEndPoint => Client.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    /// <summary>Lets <paramref name="count"/> held or later <c>PUBLISH</c> writes complete.</summary>
    public void ReleasePublishes(int count = 1) => publishReleases.Release(count);

    /// <summary>Lets a held <c>SUBACK</c> write complete.</summary>
    public void ReleaseSuback() => subackReleased.TrySetResult();

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => Client.ReadAsync(buffer, cancellationToken);

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        // The fixed header's high nibble is the packet type.
        var type = bytes.Span[0] >> 4;
        if (type == PublishType)
        {
            publishStarts.Release();
            await publishReleases.WaitAsync(publishIgnoresCancellation ? CancellationToken.None : cancellationToken);
        }
        else if (type == SubscribeAcknowledgementType && holdsSuback)
        {
            subackStarted.TrySetResult();
            await subackReleased.Task.WaitAsync(cancellationToken);
        }

        await Client.WriteAsync(bytes, publishIgnoresCancellation ? CancellationToken.None : cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort() => Client.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => Client.DisposeAsync();
}
