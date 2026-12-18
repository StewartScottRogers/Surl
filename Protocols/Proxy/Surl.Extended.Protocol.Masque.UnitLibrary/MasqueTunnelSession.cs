using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The user-space TCP and UDP endpoints of one CONNECT-IP session (BL-2800, BL-2882): one <see cref="TunnelEndpoint"/> for each tunnel address the tunnel
/// carries, listening on every port <see cref="MasqueTunnelListeners"/> has bound and handing each connection (TCP) or flow (UDP) a client opens to the
/// queue of that port. Its packets go to the sink the tunnel gave; it is ended by <see cref="MasqueTunnelListeners.CloseSessionAsync"/>.
/// </summary>
internal sealed class MasqueTunnelSession : IAsyncDisposable
{
    private readonly Dictionary<IPAddress, TunnelEndpoint> endpoints = [];
    private readonly Dictionary<(IPAddress Address, ushort Port), Feed> feeds = [];
    private readonly Dictionary<(IPAddress Address, ushort Port), Feed> datagramFeeds = [];
    private readonly Lock gate = new();

    /// <summary>Creates the endpoints.</summary>
    /// <param name="addresses">The tunnel addresses; each gets an endpoint, which speaks its family.</param>
    /// <param name="sink">Where the endpoints' packets go.</param>
    /// <param name="timeProvider">The clock of the TCP timers.</param>
    /// <param name="identifiers">Where the TCP initial sequence numbers come from.</param>
    public MasqueTunnelSession(IEnumerable<IPAddress> addresses, ITunnelPacketSink sink, TimeProvider timeProvider, IIdentifierRandom identifiers)
    {
        foreach (var address in addresses)
        {
            endpoints[address] = new TunnelEndpoint(address, sink, timeProvider, identifiers, MasqueTunnelListeners.TunnelMtu);
        }
    }

    /// <summary>Gives a TCP packet addressed to <paramref name="destination"/> to its endpoint, which answers an unserved port with a RST.</summary>
    /// <param name="destination">One of the tunnel addresses.</param>
    /// <param name="packet">The whole IP packet.</param>
    public void Receive(IPAddress destination, ReadOnlySpan<byte> packet) => endpoints[destination].Receive(packet);

    /// <summary>Starts accepting connections to a port and queueing them on <paramref name="port"/>.</summary>
    /// <param name="address">A tunnel address.</param>
    /// <param name="portNumber">The port.</param>
    /// <param name="port">The queue the accepted connections go to.</param>
    /// <param name="tlsUpgrader">Runs the TLS handshake of a connection whose server upgrades; may be null.</param>
    public void Listen(IPAddress address, ushort portNumber, MasqueTunnelListeners.BoundPort port, ITlsStreamUpgrader? tlsUpgrader)
    {
        var listener = endpoints[address].ListenTcp(portNumber, tlsUpgrader, port.ListenUrl);
        var stop = new CancellationTokenSource();
        var feed = new Feed(listener, stop, FeedAsync(listener, port, stop.Token));
        lock (gate)
        {
            feeds[(address, portNumber)] = feed;
        }
    }

    /// <summary>Starts serving UDP datagrams to a port and queueing the flows they open on <paramref name="port"/>.</summary>
    /// <param name="address">A tunnel address.</param>
    /// <param name="portNumber">The port.</param>
    /// <param name="port">The queue the opened flows go to.</param>
    public void ListenDatagrams(IPAddress address, ushort portNumber, MasqueTunnelListeners.BoundDatagramPort port)
    {
        var listener = endpoints[address].ListenUdp(portNumber);
        var stop = new CancellationTokenSource();
        var feed = new Feed(listener, stop, FeedDatagramsAsync(listener, port, stop.Token));
        lock (gate)
        {
            datagramFeeds[(address, portNumber)] = feed;
        }
    }

    /// <summary>Stops serving a UDP port and waits for the feed to end.</summary>
    /// <param name="address">A tunnel address.</param>
    /// <param name="portNumber">The port.</param>
    /// <returns>A task that completes when no flow can arrive from this session for the port.</returns>
    public Task StopListeningDatagramsAsync(IPAddress address, ushort portNumber)
    {
        Feed feed;
        lock (gate)
        {
            feed = datagramFeeds[(address, portNumber)];
            datagramFeeds.Remove((address, portNumber));
        }

        return feed.StopAsync();
    }

    /// <summary>Stops listening on a port and waits for the feed to end.</summary>
    /// <param name="address">A tunnel address.</param>
    /// <param name="portNumber">The port.</param>
    /// <returns>A task that completes when no connection can arrive from this session for the port.</returns>
    public Task StopListeningAsync(IPAddress address, ushort portNumber)
    {
        Feed feed;
        lock (gate)
        {
            feed = feeds[(address, portNumber)];
            feeds.Remove((address, portNumber));
        }

        return feed.StopAsync();
    }

    /// <summary>Resets every connection, so each client is told with a RST, ends every datagram flow and stops every feed.</summary>
    /// <returns>A task that completes when every feed has ended.</returns>
    public async ValueTask DisposeAsync()
    {
        foreach (var endpoint in endpoints.Values)
        {
            endpoint.AbortConnections();
            endpoint.EndDatagramFlows();
        }

        List<Feed> stopping;
        lock (gate)
        {
            stopping = [.. feeds.Values, .. datagramFeeds.Values];
            feeds.Clear();
            datagramFeeds.Clear();
        }

        await Task.WhenAll(stopping.Select(feed => feed.StopAsync()));
    }

    // The queue is completed only after the feed of every session has ended, so a write here cannot fail.
    private static async Task FeedAsync(TunnelTcpListener listener, MasqueTunnelListeners.BoundPort port, CancellationToken stopped)
    {
        try
        {
            while (true)
            {
                port.Connections.Writer.TryWrite(await listener.AcceptAsync(stopped));
            }
        }
        catch (OperationCanceledException)
        {
            // The port was unbound or the session ended while a connection was awaited.
        }
    }

    private static async Task FeedDatagramsAsync(TunnelUdpListener listener, MasqueTunnelListeners.BoundDatagramPort port, CancellationToken stopped)
    {
        try
        {
            while (true)
            {
                port.Flows.Writer.TryWrite(await listener.AcceptFlowAsync(stopped));
            }
        }
        catch (OperationCanceledException)
        {
            // The port was unbound or the session ended while a flow was awaited.
        }
    }

    private sealed class Feed(IAsyncDisposable listener, CancellationTokenSource stop, Task running)
    {
        public async Task StopAsync()
        {
            await stop.CancelAsync();
            await running;
            await listener.DisposeAsync();
            stop.Dispose();
        }
    }
}
