namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// A queue message sent under <c>client</c> or <c>client-individual</c> and not yet settled by <c>ACK</c> or <c>NACK</c>.
/// </summary>
/// <param name="Sequence">The order it was sent in on the session, which <c>client</c> mode's cumulative settling follows.</param>
/// <param name="Subscription">The subscription it was sent to.</param>
/// <param name="DeliveryTag">The bus queue's delivery tag.</param>
internal sealed record StompOutstandingMessage(long Sequence, StompSubscription Subscription, long DeliveryTag);
