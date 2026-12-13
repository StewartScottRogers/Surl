using Surl.Extended.Protocol.Masque;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Starts a listen URL whose host is the address of a tunnel inside that tunnel and every other through the socket factory
/// (ADR-0216 decision 5, BL-2883; ADR-0219 decision 5, BL-2713). The protocol servers and their stores are the instance's own either way, so a
/// tunnel listen URL and a loopback one serve the same content.
/// </summary>
internal sealed class TunnelRoutingListenerFactory : IListenerFactory
{
    private readonly IListenerFactory sockets;
    private readonly IReadOnlyList<(Func<string, bool> IsTunnelHost, IListenerFactory Listeners)> tunnels;

    /// <summary>Routes the MASQUE proxy's tunnel address inside <paramref name="tunnel"/>.</summary>
    /// <param name="sockets">The factory every other listen URL goes through.</param>
    /// <param name="tunnel">The factory of the MASQUE tunnel listen URLs.</param>
    internal TunnelRoutingListenerFactory(IListenerFactory sockets, MasqueTunnelListeners tunnel)
        : this(sockets, [(tunnel.IsTunnelHost, tunnel)])
    {
    }

    private TunnelRoutingListenerFactory(IListenerFactory sockets, IReadOnlyList<(Func<string, bool> IsTunnelHost, IListenerFactory Listeners)> tunnels)
    {
        this.sockets = sockets;
        this.tunnels = tunnels;
    }

    /// <summary>Routes the tunnels an instance holds, none, one or both, over <paramref name="sockets"/>.</summary>
    /// <param name="sockets">The factory every other listen URL goes through.</param>
    /// <param name="masque">The MASQUE tunnel, or <see langword="null"/>.</param>
    /// <param name="wireGuard">The WireGuard tunnel, or <see langword="null"/>.</param>
    /// <returns><paramref name="sockets"/> itself when there is no tunnel.</returns>
    internal static IListenerFactory Over(IListenerFactory sockets, MasqueTunnelComposition? masque, WireGuardTunnelComposition? wireGuard)
    {
        List<(Func<string, bool>, IListenerFactory)> tunnels = [];
        if (masque is not null)
        {
            tunnels.Add((masque.Listeners.IsTunnelHost, masque.Listeners));
        }

        if (wireGuard is not null)
        {
            tunnels.Add((wireGuard.Tunnel.Listeners.IsTunnelHost, wireGuard.Tunnel.Listeners));
        }

        return tunnels.Count == 0 ? sockets : new TunnelRoutingListenerFactory(sockets, tunnels);
    }

    /// <inheritdoc/>
    public ValueTask<IConnectionListener> StartConnectionListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken) =>
        FactoryFor(listenUrl).StartConnectionListenerAsync(listenUrl, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken) =>
        FactoryFor(listenUrl).StartDatagramListenerAsync(listenUrl, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<SharedPortListeners> StartSharedPortListenersAsync(ListenUrl listenUrl, CancellationToken cancellationToken) =>
        FactoryFor(listenUrl).StartSharedPortListenersAsync(listenUrl, cancellationToken);

    // A listen URL on a UNIX socket, pipe or VM socket has no IP host, so none of them is a tunnel host.
    private IListenerFactory FactoryFor(ListenUrl listenUrl)
    {
        foreach (var (isTunnelHost, listeners) in tunnels)
        {
            if (isTunnelHost(listenUrl.Host))
            {
                return listeners;
            }
        }

        return sockets;
    }
}
