using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A <see cref="Mqtt5TestPipeConnection"/> on which the write of a <c>PUBLISH</c> never
/// completes, not even when it is cancelled: a delivery in progress that never ends. Every other
/// write goes to the pipe.
/// </summary>
internal sealed class Mqtt5StuckDeliveryConnection : IConnection
{
    private readonly TaskCompletionSource stopRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource deliveryStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource neverWritten = new();

    /// <summary>The client's side: what it sends and what it has been sent.</summary>
    public Mqtt5TestPipeConnection Client { get; } = new();

    /// <summary>Completes once the broker cancels the stuck delivery, so as to stop its sending.</summary>
    public Task StopRequested => stopRequested.Task;

    /// <summary>Completes once the write of a <c>PUBLISH</c> has started.</summary>
    public Task DeliveryStarted => deliveryStarted.Task;

    /// <summary>Whether the broker aborted the connection.</summary>
    public bool Aborted { get; private set; }

    public EndPoint LocalEndPoint => Client.LocalEndPoint;

    public EndPoint RemoteEndPoint => Client.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => Client.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        // The fixed header's high nibble is the packet type; 3 is PUBLISH.
        if (bytes.Span[0] >> 4 != 3)
        {
            return Client.WriteAsync(bytes, cancellationToken);
        }

        cancellationToken.Register(() => stopRequested.TrySetResult());
        deliveryStarted.TrySetResult();
        return new ValueTask(neverWritten.Task);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort() => Aborted = true;

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
