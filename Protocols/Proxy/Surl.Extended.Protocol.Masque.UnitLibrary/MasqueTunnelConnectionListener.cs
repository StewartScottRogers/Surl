using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IConnectionListener"/> for one TCP port on a tunnel address: it hands out each connection that arrived in any
/// CONNECT-IP tunnel as a socket's accept would, with the client's inner address and port as its remote end point. Disposing it
/// frees the port and resets the connections not yet accepted.
/// </summary>
internal sealed class MasqueTunnelConnectionListener(
    ListenUrl listenUrl, IPEndPoint boundEndPoint, MasqueTunnelListeners.BoundPort port, Func<ValueTask> unbind) : IConnectionListener
{
    private int disposed;

    /// <inheritdoc />
    public ListenUrl ListenUrl { get; } = listenUrl;

    /// <inheritdoc />
    public IReadOnlyList<EndPoint> BoundEndPoints { get; } = [boundEndPoint];

    /// <inheritdoc />
    public async ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await port.Connections.Reader.ReadAsync(cancellationToken);
        }
        catch (ChannelClosedException)
        {
            throw new ObjectDisposedException(nameof(MasqueTunnelConnectionListener));
        }
    }

    /// <summary>Waits until a connection is queued for the server, without taking it.</summary>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>A task that completes when <see cref="AcceptAsync"/> would not wait.</returns>
    internal ValueTask<bool> WaitForConnectionAsync(CancellationToken cancellationToken) => port.Connections.Reader.WaitToReadAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Interlocked.Exchange(ref disposed, 1) == 0 ? unbind() : ValueTask.CompletedTask;
}
