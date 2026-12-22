using System.Net;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IDatagramListener"/> for one UDP port on a tunnel address: it hands out one flow for each inner address and port that
/// sent to the port in any CONNECT-IP tunnel, as a socket listener does, with the client's inner address and port as the flow's remote
/// end point. Disposing it frees the port and ends the flows not yet accepted.
/// </summary>
internal sealed class MasqueTunnelDatagramListener(
    ListenUrl listenUrl, IPEndPoint boundEndPoint, MasqueTunnelListeners.BoundDatagramPort port, Func<ValueTask> unbind) : IDatagramListener
{
    private int disposed;

    /// <inheritdoc />
    public ListenUrl ListenUrl { get; } = listenUrl;

    /// <inheritdoc />
    public IReadOnlyList<EndPoint> BoundEndPoints { get; } = [boundEndPoint];

    /// <inheritdoc />
    public async ValueTask<IDatagramFlow> AcceptFlowAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await port.Flows.Reader.ReadAsync(cancellationToken);
        }
        catch (ChannelClosedException)
        {
            throw new ObjectDisposedException(nameof(MasqueTunnelDatagramListener));
        }
    }

    /// <summary>Waits until a flow is queued for the server, without taking it.</summary>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>A task that completes when <see cref="AcceptFlowAsync"/> would not wait.</returns>
    internal ValueTask<bool> WaitForFlowAsync(CancellationToken cancellationToken) => port.Flows.Reader.WaitToReadAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Interlocked.Exchange(ref disposed, 1) == 0 ? unbind() : ValueTask.CompletedTask;
}
