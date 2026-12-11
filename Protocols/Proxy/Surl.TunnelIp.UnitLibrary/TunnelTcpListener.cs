using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// A TCP port the endpoint listens on inside the tunnel. Each connection whose final handshake ACK arrives is handed out by
/// <see cref="AcceptAsync"/> as an <see cref="IConnection"/>, as a socket's accept would.
/// </summary>
public sealed class TunnelTcpListener : IAsyncDisposable
{
    private readonly TcpStack stack;
    private readonly Channel<IConnection> established;
    private int disposed;

    internal TunnelTcpListener(TcpStack stack, ushort port, int maxPendingAccepts)
    {
        this.stack = stack;
        Port = port;
        established = Channel.CreateBounded<IConnection>(maxPendingAccepts);
    }

    /// <summary>The port listened on.</summary>
    public ushort Port { get; }

    /// <summary>Waits for the next established connection.</summary>
    /// <param name="cancellationToken">Cuts the wait off with <see cref="OperationCanceledException"/>.</param>
    /// <returns>The connection; its remote end point is the client's inner address and port.</returns>
    /// <exception cref="ObjectDisposedException">The listener was disposed.</exception>
    public async ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await established.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            throw new ObjectDisposedException(nameof(TunnelTcpListener));
        }
    }

    /// <summary>Stops listening: later SYNs to the port get a reset and connections still waiting to be accepted are reset. Accepted connections are unaffected.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            stack.RemoveListener(Port);
            established.Writer.TryComplete();
            while (established.Reader.TryRead(out var waiting))
            {
                waiting.Abort();
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Queues an established connection; false when the listener is disposed or its accept queue is full.</summary>
    internal bool TryEnqueue(IConnection connection) => established.Writer.TryWrite(connection);
}
