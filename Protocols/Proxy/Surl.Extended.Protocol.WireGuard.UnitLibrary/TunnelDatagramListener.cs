using System.Net;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// An <see cref="IDatagramListener"/> for one UDP port inside the tunnel: it hands out one flow per inner address and port that sends to it,
/// as a socket listener does, with the client's inner address and port as the flow's remote end point.
/// </summary>
internal sealed class TunnelDatagramListener(ListenUrl listenUrl, IPEndPoint boundEndPoint, TunnelUdpListener inner) : IDatagramListener
{
    /// <inheritdoc />
    public ListenUrl ListenUrl { get; } = listenUrl;

    /// <inheritdoc />
    public IReadOnlyList<EndPoint> BoundEndPoints { get; } = [boundEndPoint];

    /// <inheritdoc />
    public ValueTask<IDatagramFlow> AcceptFlowAsync(CancellationToken cancellationToken) => inner.AcceptFlowAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
