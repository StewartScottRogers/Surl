using Surl.Protocol.Abstractions;

namespace Surl.MessageBus;

/// <summary>
/// The exchange a server is serving, as the bus names it on every change and fault an operation
/// causes (ADR-0124, decisions 1 and 4): a <see cref="BusConnection"/> names its own, and the forms
/// of <see cref="MessageBus.Publish(BusMessage, string?, BusExchange?)"/>,
/// <see cref="MessageBus.PublishToQueue(string, BusMessage, string?, BusExchange?)"/>,
/// <see cref="MessageBus.CreateLog(string, BusExchange?)"/> and
/// <see cref="MessageBus.CommitOffset(string?, string, string, long, int, string?, BusExchange?)"/>
/// outside a connection name the one they are given.
/// </summary>
/// <param name="ExchangeId">The exchange's <c>ExchangeContext.ExchangeId</c>.</param>
/// <param name="ListenUrl">The listen URL that accepted the exchange, bound port included.</param>
/// <param name="Scheme">The exchange's scheme.</param>
public sealed record BusExchange(long ExchangeId, string ListenUrl, string Scheme)
{
    /// <summary>
    /// Takes the exchange a server was handed: its ID, its listen URL as the instance reports it
    /// and its scheme.
    /// </summary>
    /// <param name="context">The exchange context.</param>
    /// <returns>What the bus names the exchange's changes and faults with.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public static BusExchange Of(ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return new BusExchange(context.ExchangeId, ReportedListenUrl.Format(context.ListenUrl), context.Scheme);
    }
}
