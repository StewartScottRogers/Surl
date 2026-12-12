using Surl.Extended.Protocol.Masque;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Starts a listen URL whose host is the MASQUE proxy's address inside the CONNECT-IP tunnel and every other through the socket factory
/// (ADR-0216 decision 5, BL-2883). The protocol servers and their stores are the instance's own either way, so a tunnel listen URL and a
/// loopback one serve the same content.
/// </summary>
/// <param name="sockets">The factory every other listen URL goes through.</param>
/// <param name="tunnel">The factory of the tunnel listen URLs.</param>
internal sealed class TunnelRoutingListenerFactory(IListenerFactory sockets, MasqueTunnelListeners tunnel) : IListenerFactory
{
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
    private IListenerFactory FactoryFor(ListenUrl listenUrl) => tunnel.IsTunnelHost(listenUrl.Host) ? tunnel : sockets;
}
