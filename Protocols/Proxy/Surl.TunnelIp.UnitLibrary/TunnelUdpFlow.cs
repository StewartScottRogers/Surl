using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.TunnelIp;

/// <summary>
/// Everything one inner address and port sends to one local port of the tunnel endpoint, as an <see cref="IDatagramFlow"/>: the transport a
/// datagram server answers inside the tunnel. Datagrams from any other inner endpoint never reach it. After
/// <see cref="MoveToNewLocalPortAsync"/> it sends from, and receives on, a fresh port of its own; the listen port stays with the listener.
/// </summary>
/// <remarks>Not safe for concurrent calls from the server's side; the tunnel delivers to it from its own thread.</remarks>
internal sealed class TunnelUdpFlow : IDatagramFlow
{
    private readonly UdpStack stack;
    private readonly IPEndPoint remote;
    private readonly Channel<ReadOnlyMemory<byte>> inbox = Channel.CreateBounded<ReadOnlyMemory<byte>>(
        new BoundedChannelOptions(UdpStack.FlowInboxCapacity) { SingleReader = true });
    private int currentPort;
    private int movedPort = -1;
    private int ended;

    internal TunnelUdpFlow(UdpStack stack, IPEndPoint remote, ushort listenPort, ReadOnlyMemory<byte> firstDatagram)
    {
        this.stack = stack;
        this.remote = remote;
        currentPort = listenPort;
        ListenPort = listenPort;
        FirstDatagram = firstDatagram;
    }

    /// <inheritdoc />
    public EndPoint LocalEndPoint => new IPEndPoint(stack.Address, Volatile.Read(ref currentPort));

    /// <inheritdoc />
    public EndPoint RemoteEndPoint => remote;

    /// <inheritdoc />
    public ReadOnlyMemory<byte> FirstDatagram { get; }

    /// <summary>The port of the listener that opened the flow.</summary>
    internal ushort ListenPort { get; }

    /// <summary>The port the flow moved to, or null while it still uses the listen port.</summary>
    internal ushort? MovedPort => movedPort < 0 ? null : (ushort)movedPort;

    /// <summary>Called by the stack, under its lock, once the flow has a port of its own.</summary>
    internal void SetMovedPort(ushort port)
    {
        movedPort = port;
        Volatile.Write(ref currentPort, port);
    }

    /// <summary>Hands the flow a datagram its peer sent to <paramref name="localPort"/>; dropped when that is not the flow's current port or the inbox is full.</summary>
    internal bool Deliver(ushort localPort, ReadOnlyMemory<byte> datagram) =>
        localPort == Volatile.Read(ref currentPort) && inbox.Writer.TryWrite(datagram);

    /// <summary>Ends the flow without touching the stack's table: later reads and sends throw <see cref="ObjectDisposedException"/>.</summary>
    internal void End()
    {
        Volatile.Write(ref ended, 1);
        inbox.Writer.TryComplete();
    }

    /// <summary>Ends the flow and takes it, with the port it moved to, out of the stack's table; calling it twice is harmless.</summary>
    internal void Close()
    {
        End();
        stack.Remove(this, remote);
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">The flow was disposed or the tunnel was stopped.</exception>
    public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken)
    {
        ThrowIfUnusable(cancellationToken);
        try
        {
            return await inbox.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            throw new ObjectDisposedException(nameof(TunnelUdpFlow));
        }
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">The flow was disposed or the tunnel was stopped.</exception>
    /// <exception cref="IOException">The datagram does not fit one IP packet.</exception>
    public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
    {
        ThrowIfUnusable(cancellationToken);
        stack.Send(remote, (ushort)Volatile.Read(ref currentPort), datagram);

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">The flow was disposed or the tunnel was stopped.</exception>
    /// <exception cref="IOException">Every ephemeral port is taken.</exception>
    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken)
    {
        ThrowIfUnusable(cancellationToken);
        stack.Move(this);

        return ValueTask.CompletedTask;
    }

    /// <summary>Ends the flow and gives back the port it moved to; calling it twice is harmless.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        Close();

        return ValueTask.CompletedTask;
    }

    private void ThrowIfUnusable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(Volatile.Read(ref ended) != 0, this);
    }
}
