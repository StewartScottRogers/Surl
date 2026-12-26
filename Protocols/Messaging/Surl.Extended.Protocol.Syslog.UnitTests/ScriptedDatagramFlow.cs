using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>A flow that delivers scripted datagrams, then waits for the exchange to be cancelled.</summary>
internal sealed class ScriptedDatagramFlow(params byte[][] datagrams) : IDatagramFlow
{
    private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int next = 1;

    /// <summary>Completes once the server has asked for more than there is.</summary>
    public Task Drained => drained.Task;

    public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 514);

    public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 40000);

    public ReadOnlyMemory<byte> FirstDatagram => datagrams[0];

    public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (next < datagrams.Length)
        {
            return datagrams[next++];
        }

        drained.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return default;
    }

    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Nothing is ever sent to a syslog sender.");

    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) =>
        throw new InvalidOperationException("A syslog flow never moves.");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
