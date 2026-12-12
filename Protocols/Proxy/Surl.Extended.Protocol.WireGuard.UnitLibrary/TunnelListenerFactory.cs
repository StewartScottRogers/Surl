using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The <see cref="IListenerFactory"/> of the tunnel (ADR-0219 decision 5): it binds a port on the tunnel's own address instead of a socket,
/// so a composed server serves the connections that arrive inside the WireGuard tunnel. It takes only a listen URL whose host is the
/// tunnel address; the composition applies that rule by address and starts every other listen URL through the socket factory.
/// Port 0 takes the next free port from <see cref="FirstEphemeralPort"/> up. Datagram listeners (BL-2790) serve UDP ports inside the tunnel the same way, in a port space of their own.
/// </summary>
public sealed class TunnelListenerFactory : IListenerFactory
{
    /// <summary>The first port a listen URL with port 0 can get.</summary>
    public const ushort FirstEphemeralPort = 49152;

    private readonly IPAddress address;
    private readonly TunnelEndpoint endpoint;
    private readonly ITlsStreamUpgrader? tlsUpgrader;
    private readonly Lock gate = new();
    private int nextEphemeralPort = FirstEphemeralPort;
    private int nextEphemeralUdpPort = FirstEphemeralPort;

    internal TunnelListenerFactory(IPAddress address, TunnelEndpoint endpoint, ITlsStreamUpgrader? tlsUpgrader)
    {
        this.address = address;
        this.endpoint = endpoint;
        this.tlsUpgrader = tlsUpgrader;
    }

    /// <summary>Whether <paramref name="host"/> is the tunnel's own address, which makes a listen URL a tunnel listen URL.</summary>
    /// <param name="host">The host of a listen URL.</param>
    /// <returns><see langword="true"/> when the factory serves it.</returns>
    public bool IsTunnelHost(string host) => IPAddress.TryParse(host, out IPAddress? parsed) && parsed.Equals(address);

    /// <inheritdoc />
    public ValueTask<IConnectionListener> StartConnectionListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        if (!IsTunnelHost(listenUrl.Host))
        {
            throw new ListenerBindException(listenUrl, null, ListenerBindFailure.AddressNotAvailable, null);
        }

        (TunnelTcpListener listener, ushort port) = Bind(listenUrl, port => endpoint.ListenTcp(port, tlsUpgrader, listenUrl), ref nextEphemeralPort);

        return ValueTask.FromResult<IConnectionListener>(
            new TunnelConnectionListener(listenUrl.WithBoundPort(port), new IPEndPoint(address, port), listener));
    }

    /// <inheritdoc />
    public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        if (!IsTunnelHost(listenUrl.Host))
        {
            throw new ListenerBindException(listenUrl, null, ListenerBindFailure.AddressNotAvailable, null);
        }

        (TunnelUdpListener listener, ushort port) = Bind(listenUrl, endpoint.ListenUdp, ref nextEphemeralUdpPort);

        return ValueTask.FromResult<IDatagramListener>(
            new TunnelDatagramListener(listenUrl.WithBoundPort(port), new IPEndPoint(address, port), listener));
    }

    /// <summary>Binds the named port, or with port 0 the next free one from <see cref="FirstEphemeralPort"/>; TCP and UDP ports are separate spaces.</summary>
    private (TListener Listener, ushort Port) Bind<TListener>(ListenUrl listenUrl, Func<ushort, TListener> listen, ref int nextEphemeral)
    {
        if (listenUrl.Port != 0)
        {
            return (ListenOn((ushort)listenUrl.Port, listenUrl, listen), (ushort)listenUrl.Port);
        }

        lock (gate)
        {
            while (nextEphemeral <= ushort.MaxValue)
            {
                ushort candidate = (ushort)nextEphemeral++;
                try
                {
                    return (listen(candidate), candidate);
                }
                catch (InvalidOperationException)
                {
                    // The port is taken by a listen URL that named it; try the next.
                }
            }
        }

        throw new ListenerBindException(listenUrl, null, ListenerBindFailure.AddressInUse, null);
    }

    private TListener ListenOn<TListener>(ushort port, ListenUrl listenUrl, Func<ushort, TListener> listen)
    {
        try
        {
            return listen(port);
        }
        catch (InvalidOperationException exception)
        {
            throw new ListenerBindException(listenUrl, new IPEndPoint(address, port), ListenerBindFailure.AddressInUse, exception);
        }
    }
}
