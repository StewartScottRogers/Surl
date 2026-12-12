using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// A UDP port the endpoint serves inside the tunnel. The first datagram from each inner address and port opens a flow, which
/// <see cref="AcceptFlowAsync"/> hands out as a socket listener's accept would.
/// </summary>
public sealed class TunnelUdpListener : IAsyncDisposable
{
    private readonly UdpStack stack;
    private readonly Channel<TunnelUdpFlow> opened = Channel.CreateBounded<TunnelUdpFlow>(UdpStack.MaxPendingAccepts);
    private int disposed;

    internal TunnelUdpListener(UdpStack stack, ushort port)
    {
        this.stack = stack;
        Port = port;
    }

    /// <summary>The port served.</summary>
    public ushort Port { get; }

    /// <summary>Waits for the first datagram from an inner endpoint that has no open flow.</summary>
    /// <param name="cancellationToken">Cuts the wait off with <see cref="OperationCanceledException"/>.</param>
    /// <returns>The flow; its remote end point is the client's inner address and port.</returns>
    /// <exception cref="ObjectDisposedException">The listener was disposed.</exception>
    public async ValueTask<IDatagramFlow> AcceptFlowAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await opened.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            throw new ObjectDisposedException(nameof(TunnelUdpListener));
        }
    }

    /// <summary>Stops serving: later datagrams to the port get ICMP port unreachable, and flows still waiting to be accepted end. Accepted flows are unaffected.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            stack.RemoveListener(Port);
            opened.Writer.TryComplete();
            while (opened.Reader.TryRead(out var waiting))
            {
                waiting.Close();
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Queues a new flow; false when the listener is disposed or its accept queue is full.</summary>
    internal bool TryEnqueue(TunnelUdpFlow flow) => opened.Writer.TryWrite(flow);
}
