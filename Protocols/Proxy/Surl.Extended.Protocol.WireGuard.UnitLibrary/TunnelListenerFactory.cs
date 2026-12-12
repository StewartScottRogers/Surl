using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The <see cref="IListenerFactory"/> of the tunnel (ADR-0219 decision 5): it binds a port on the tunnel's own address instead of a socket,
/// so a composed server serves the connections that arrive inside the WireGuard tunnel. It takes only a listen URL whose host is the
/// tunnel address; the composition applies that rule by address and starts every other listen URL through the socket factory.
/// Port 0 takes the next free port from <see cref="FirstEphemeralPort"/> up. Datagram listeners (UDP inside the tunnel) are not served yet.
/// </summary>
public sealed class TunnelListenerFactory : IListenerFactory
{
    /// <summary>The first port a listen URL with port 0 can get.</summary>
    public const ushort FirstEphemeralPort = 49152;

    private readonly IPAddress address;
    private readonly TunnelEndpoint endpoint;
    private readonly Lock gate = new();
    private int nextEphemeralPort = FirstEphemeralPort;

    internal TunnelListenerFactory(IPAddress address, TunnelEndpoint endpoint)
    {
        this.address = address;
        this.endpoint = endpoint;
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

        (TunnelTcpListener listener, ushort port) = Bind(listenUrl);

        return ValueTask.FromResult<IConnectionListener>(
            new TunnelConnectionListener(listenUrl.WithBoundPort(port), new IPEndPoint(address, port), listener));
    }

    /// <inheritdoc />
    public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);

        throw new ListenerBindException(
            listenUrl, null, ListenerBindFailure.Other, new NotSupportedException("UDP inside a WireGuard tunnel is not served yet."));
    }

    private (TunnelTcpListener Listener, ushort Port) Bind(ListenUrl listenUrl)
    {
        if (listenUrl.Port != 0)
        {
            return (ListenOn((ushort)listenUrl.Port, listenUrl), (ushort)listenUrl.Port);
        }

        lock (gate)
        {
            while (nextEphemeralPort <= ushort.MaxValue)
            {
                ushort candidate = (ushort)nextEphemeralPort++;
                try
                {
                    return (endpoint.ListenTcp(candidate), candidate);
                }
                catch (InvalidOperationException)
                {
                    // The port is taken by a listen URL that named it; try the next.
                }
            }
        }

        throw new ListenerBindException(listenUrl, null, ListenerBindFailure.AddressInUse, null);
    }

    private TunnelTcpListener ListenOn(ushort port, ListenUrl listenUrl)
    {
        try
        {
            return endpoint.ListenTcp(port);
        }
        catch (InvalidOperationException exception)
        {
            throw new ListenerBindException(listenUrl, new IPEndPoint(address, port), ListenerBindFailure.AddressInUse, exception);
        }
    }
}
