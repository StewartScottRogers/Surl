using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A <see cref="Mqtt5TestPipeConnection"/> on which a cancelled read does not end until
/// <see cref="EndTheCancelledRead"/> is called: the moment between an exchange's cancellation
/// and the broker acting on it, held open.
/// </summary>
internal sealed class Mqtt5SlowToCancelReadConnection : IConnection
{
    private readonly TaskCompletionSource cancelledReadEnds = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The client's side: what it sends and what it has been sent.</summary>
    public Mqtt5TestPipeConnection Client { get; } = new();

    public EndPoint LocalEndPoint => Client.LocalEndPoint;

    public EndPoint RemoteEndPoint => Client.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    /// <summary>Lets a read that has been cancelled end.</summary>
    public void EndTheCancelledRead() => cancelledReadEnds.TrySetResult();

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await Client.ReadAsync(buffer, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await cancelledReadEnds.Task;
            throw;
        }
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => Client.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public void Abort()
    {
    }

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
