using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// Wraps a passive listener the engine's opener started, so the connection it accepts is handed
/// out through its exchange's <see cref="ExchangeDataConnections"/> (ADR-0052, decision 9), once its
/// PROXY protocol header has been read when the exchange asks for one (ADR-0239).
/// </summary>
/// <param name="listener">The listener the opener started.</param>
/// <param name="owner">The exchange's data connections.</param>
internal sealed class ExchangePassiveDataListener(IPassiveDataListener listener, ExchangeDataConnections owner)
    : IPassiveDataListener
{
    /// <inheritdoc/>
    public IPEndPoint LocalEndPoint => listener.LocalEndPoint;

    /// <inheritdoc/>
    public async ValueTask<IConnection> AcceptAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (owner.ProxyProtocolHeaderClock is not { } clock)
        {
            return owner.Opened(await listener.AcceptAsync(timeout, cancellationToken), "passive from");
        }

        // One clock over the accept and the header, so together they wait no longer than the accept alone did.
        using var headerTimeout = new CancellationTokenSource(timeout, clock);
        var connection = await listener.AcceptAsync(timeout, cancellationToken);
        await owner.ReadProxyProtocolHeaderAsync(connection, headerTimeout.Token, cancellationToken);

        return owner.Opened(connection, "passive from");
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        owner.Forget(this);

        return listener.DisposeAsync();
    }
}
