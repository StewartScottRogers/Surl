using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The <see cref="IListenerFactory"/> of the CONNECT-IP tunnels (ADR-0216 decision 5, BL-2800): it binds a port on the MASQUE proxy's own
/// address (<c>--masque-address</c>, and the IPv6 one when the tunnel carries IPv6) instead of a socket, so a composed server serves the TCP
/// connections made inside any CONNECT-IP tunnel of the instance. It takes only a listen URL whose host is a tunnel address; the composition
/// applies that rule by address and starts every other listen URL through the socket factory. Unlike the WireGuard peer, which is one tunnel,
/// the instance has a tunnel for each CONNECT-IP session, so a bound port is a queue that every open session's endpoint feeds
/// (<see cref="MasqueTunnelSession"/>) and a session that opens later listens on every port already bound. Port 0 takes the lowest free
/// port from <see cref="FirstEphemeralPort"/> up. A datagram listen URL on the tunnel address (BL-2882) binds a UDP port, a port space of its own, in the same way: a queue of
/// flows, one for each inner address and port that sends to it, which every open session feeds.
/// </summary>
public sealed class MasqueTunnelListeners : IListenerFactory
{
    /// <summary>The first port a listen URL with port 0 can get.</summary>
    public const ushort FirstEphemeralPort = 49152;

    /// <summary>The MTU of the endpoint of every session: the IPv6 minimum (RFC 8200 section 5), so a segment fits any datagram a client accepts.</summary>
    public const int TunnelMtu = 1280;

    private readonly IReadOnlyList<IPAddress> addresses;
    private readonly TimeProvider timeProvider;
    private readonly IIdentifierRandom identifiers;
    private readonly ITlsStreamUpgrader? tlsUpgrader;
    private readonly Lock gate = new();
    private readonly Dictionary<(IPAddress Address, ushort Port), BoundPort> bound = [];
    private readonly Dictionary<(IPAddress Address, ushort Port), BoundDatagramPort> boundDatagram = [];
    private readonly List<MasqueTunnelSession> sessions = [];

    /// <summary>Creates the factory of an instance.</summary>
    /// <param name="settings">The tunnel addresses: the proxy's IPv4 address, and its IPv6 one when <see cref="MasqueIpSettings.IsIpv6Enabled"/>.</param>
    /// <param name="timeProvider">The clock of the TCP timers of every session.</param>
    /// <param name="identifiers">Where the TCP initial sequence numbers come from; a seeded source makes them repeat.</param>
    /// <param name="tlsUpgrader">Runs the server TLS handshake of a connection whose server upgrades to TLS; null serves no TLS and such an upgrade throws <see cref="NotSupportedException"/>.</param>
    public MasqueTunnelListeners(MasqueIpSettings settings, TimeProvider timeProvider, IIdentifierRandom identifiers, ITlsStreamUpgrader? tlsUpgrader = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(identifiers);
        addresses = settings.IsIpv6Enabled ? [settings.TunnelAddress, settings.TunnelAddressV6!] : [settings.TunnelAddress];
        this.timeProvider = timeProvider;
        this.identifiers = new LockedIdentifierRandom(identifiers);
        this.tlsUpgrader = tlsUpgrader;
    }

    /// <summary>Whether <paramref name="host"/> is a tunnel address, which makes a listen URL a tunnel listen URL.</summary>
    /// <param name="host">The host of a listen URL.</param>
    /// <returns><see langword="true"/> when the factory serves it.</returns>
    public bool IsTunnelHost(string host) => IPAddress.TryParse(host, out var parsed) && addresses.Contains(parsed);

    /// <inheritdoc />
    public ValueTask<IConnectionListener> StartConnectionListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        if (!IsTunnelHost(listenUrl.Host))
        {
            throw new ListenerBindException(listenUrl, null, ListenerBindFailure.AddressNotAvailable, null);
        }

        var address = addresses.Single(candidate => candidate.Equals(IPAddress.Parse(listenUrl.Host)));
        lock (gate)
        {
            var port = ClaimPort(listenUrl, address, bound.ContainsKey);

            var boundUrl = listenUrl.WithBoundPort(port);
            var entry = new BoundPort(boundUrl);
            bound[(address, port)] = entry;
            foreach (var session in sessions)
            {
                session.Listen(address, port, entry, tlsUpgrader);
            }

            return ValueTask.FromResult<IConnectionListener>(
                new MasqueTunnelConnectionListener(boundUrl, new IPEndPoint(address, port), entry, () => UnbindAsync(address, port)));
        }
    }

    /// <inheritdoc />
    public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        if (!IsTunnelHost(listenUrl.Host))
        {
            throw new ListenerBindException(listenUrl, null, ListenerBindFailure.AddressNotAvailable, null);
        }

        var address = addresses.Single(candidate => candidate.Equals(IPAddress.Parse(listenUrl.Host)));
        lock (gate)
        {
            var port = ClaimPort(listenUrl, address, boundDatagram.ContainsKey);
            var boundUrl = listenUrl.WithBoundPort(port);
            var entry = new BoundDatagramPort();
            boundDatagram[(address, port)] = entry;
            foreach (var session in sessions)
            {
                session.ListenDatagrams(address, port, entry);
            }

            return ValueTask.FromResult<IDatagramListener>(
                new MasqueTunnelDatagramListener(boundUrl, new IPEndPoint(address, port), entry, () => UnbindDatagramsAsync(address, port)));
        }
    }

    /// <summary>Whether a TCP port is bound on <paramref name="address"/>: until one is, TCP to the tunnel address is refused as it was before BL-2800.</summary>
    /// <param name="address">A tunnel address.</param>
    /// <returns><see langword="true"/> when some listen URL serves a port of it.</returns>
    internal bool IsListeningOn(IPAddress address)
    {
        lock (gate)
        {
            return bound.Keys.Any(key => key.Address.Equals(address));
        }
    }

    /// <summary>Whether a UDP port is bound on <paramref name="address"/>: until one is, the tunnel answers UDP to the tunnel address with ICMP port unreachable itself.</summary>
    /// <param name="address">A tunnel address.</param>
    /// <returns><see langword="true"/> when some datagram listen URL serves a port of it.</returns>
    internal bool IsServingDatagramsOn(IPAddress address)
    {
        lock (gate)
        {
            return boundDatagram.Keys.Any(key => key.Address.Equals(address));
        }
    }

    /// <summary>Opens the endpoints of one CONNECT-IP session, listening on every port already bound.</summary>
    /// <param name="sink">Where the packets the endpoints write go.</param>
    /// <returns>The session, which <see cref="CloseSessionAsync"/> ends.</returns>
    internal MasqueTunnelSession OpenSession(ITunnelPacketSink sink)
    {
        var session = new MasqueTunnelSession(addresses, sink, timeProvider, identifiers);
        lock (gate)
        {
            foreach (var ((address, port), entry) in bound)
            {
                session.Listen(address, port, entry, tlsUpgrader);
            }

            foreach (var ((address, port), entry) in boundDatagram)
            {
                session.ListenDatagrams(address, port, entry);
            }

            sessions.Add(session);
        }

        return session;
    }

    /// <summary>Ends a session: its connections are reset and its endpoints stop feeding the bound ports.</summary>
    /// <param name="session">The session <see cref="OpenSession"/> gave.</param>
    /// <returns>A task that completes when the session has stopped.</returns>
    internal async ValueTask CloseSessionAsync(MasqueTunnelSession session)
    {
        lock (gate)
        {
            sessions.Remove(session);
        }

        await session.DisposeAsync();
    }

    // A named port must be free; port 0 takes the lowest free one from FirstEphemeralPort. TCP and UDP ports are separate spaces.
    private static ushort ClaimPort(ListenUrl listenUrl, IPAddress address, Func<(IPAddress, ushort), bool> isTaken)
    {
        if (listenUrl.Port != 0)
        {
            var named = (ushort)listenUrl.Port;
            return isTaken((address, named))
                ? throw new ListenerBindException(listenUrl, new IPEndPoint(address, named), ListenerBindFailure.AddressInUse, null)
                : named;
        }

        for (var port = (int)FirstEphemeralPort; port <= ushort.MaxValue; port++)
        {
            if (!isTaken((address, (ushort)port)))
            {
                return (ushort)port;
            }
        }

        throw new ListenerBindException(listenUrl, null, ListenerBindFailure.AddressInUse, null);
    }

    // Every session stops feeding the port before its queue is completed, so no connection arrives after the drain.
    private async ValueTask UnbindAsync(IPAddress address, ushort port)
    {
        BoundPort entry;
        List<Task> stops;
        lock (gate)
        {
            entry = bound[(address, port)];
            bound.Remove((address, port));
            stops = [.. sessions.Select(session => session.StopListeningAsync(address, port))];
        }

        await Task.WhenAll(stops);
        entry.Connections.Writer.TryComplete();
        while (entry.Connections.Reader.TryRead(out var waiting))
        {
            waiting.Abort();
        }
    }

    // Every session stops feeding the port before its queue is completed, so no flow arrives after the drain.
    private async ValueTask UnbindDatagramsAsync(IPAddress address, ushort port)
    {
        BoundDatagramPort entry;
        List<Task> stops;
        lock (gate)
        {
            entry = boundDatagram[(address, port)];
            boundDatagram.Remove((address, port));
            stops = [.. sessions.Select(session => session.StopListeningDatagramsAsync(address, port))];
        }

        await Task.WhenAll(stops);
        entry.Flows.Writer.TryComplete();
        while (entry.Flows.Reader.TryRead(out var waiting))
        {
            await waiting.DisposeAsync();
        }
    }

    /// <summary>A datagram listen URL's port on a tunnel address: the queue of the flows every session's endpoint opened for it.</summary>
    internal sealed class BoundDatagramPort
    {
        /// <summary>The opened flows not yet taken by the server.</summary>
        public Channel<IDatagramFlow> Flows { get; } = Channel.CreateUnbounded<IDatagramFlow>();
    }

    /// <summary>A listen URL's port on a tunnel address: the queue of the connections every session's endpoint accepted for it.</summary>
    internal sealed class BoundPort(ListenUrl listenUrl)
    {
        /// <summary>The listen URL with its bound port, which the TLS upgrader is told.</summary>
        public ListenUrl ListenUrl { get; } = listenUrl;

        /// <summary>The accepted connections not yet taken by the server.</summary>
        public Channel<IConnection> Connections { get; } = Channel.CreateUnbounded<IConnection>();
    }

    /// <summary>The endpoints of many sessions draw initial sequence numbers at once, and the injected source need not be thread safe.</summary>
    private sealed class LockedIdentifierRandom(IIdentifierRandom inner) : IIdentifierRandom
    {
        private readonly Lock sync = new();

        public void NextBytes(Span<byte> destination)
        {
            lock (sync)
            {
                inner.NextBytes(destination);
            }
        }
    }
}
