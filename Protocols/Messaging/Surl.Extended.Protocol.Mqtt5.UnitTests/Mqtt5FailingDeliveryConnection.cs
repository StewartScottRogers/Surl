using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A <see cref="Mqtt5TestPipeConnection"/> on which the write of a <c>PUBLISH</c> throws
/// <see cref="IOException"/>, as a write to a peer that reset the connection would. Every other
/// write goes to the pipe until <see cref="EveryWriteFails"/> is set.
/// </summary>
internal sealed class Mqtt5FailingDeliveryConnection : IConnection
{
    private readonly TaskCompletionSource deliveryFailed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether every write from now on throws, a <c>PUBLISH</c> or not.</summary>
    public bool EveryWriteFails { get; set; }

    /// <summary>The exception the write of any other packet throws once <see cref="EveryWriteFails"/>.</summary>
    public IOException LaterWriteFailure { get; } = new("The connection was reset.");

    /// <summary>The client's side: what it sends and what it has been sent.</summary>
    public Mqtt5TestPipeConnection Client { get; } = new();

    /// <summary>The exception the write of the <c>PUBLISH</c> throws.</summary>
    public IOException DeliveryFailure { get; } = new("The peer reset the connection during a delivery.");

    /// <summary>Completes once the write of a <c>PUBLISH</c> has been refused.</summary>
    public Task DeliveryFailed => deliveryFailed.Task;

    public EndPoint LocalEndPoint => Client.LocalEndPoint;

    public EndPoint RemoteEndPoint => Client.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => Client.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        // The fixed header's high nibble is the packet type; 3 is PUBLISH.
        if (bytes.Span[0] >> 4 == 3)
        {
            deliveryFailed.TrySetResult();
            return ValueTask.FromException(DeliveryFailure);
        }

        return EveryWriteFails
            ? ValueTask.FromException(LaterWriteFailure)
            : Client.WriteAsync(bytes, cancellationToken);
    }

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort() => Client.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => Client.DisposeAsync();
}
