using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// An <see cref="IConnectionListener"/> for one TCP port inside the tunnel: it hands out each connection that arrived in the tunnel
/// as a socket's accept would, with the client's inner address and port as its remote end point.
/// </summary>
internal sealed class TunnelConnectionListener(ListenUrl listenUrl, IPEndPoint boundEndPoint, TunnelTcpListener inner) : IConnectionListener
{
    /// <inheritdoc />
    public ListenUrl ListenUrl { get; } = listenUrl;

    /// <inheritdoc />
    public IReadOnlyList<EndPoint> BoundEndPoints { get; } = [boundEndPoint];

    /// <inheritdoc />
    public ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken) => inner.AcceptAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
