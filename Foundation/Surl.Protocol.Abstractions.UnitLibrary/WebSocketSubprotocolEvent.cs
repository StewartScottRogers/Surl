namespace Surl.Protocol.Abstractions;

/// <summary>
/// A WebSocket upgrade chose a subprotocol from the client's <c>Sec-WebSocket-Protocol</c> offer, or a subprotocol session received or
/// sent a message (ADR-0225 decision 5; BL-2876). A message is held by its type, its id and its text as the exchange log shows it,
/// with a credential already redacted by the publisher; no raw frame bytes are held.
/// </summary>
/// <param name="ExchangeId">The exchange of the upgrade, when it has one.</param>
/// <param name="Scheme">The scheme the upgrade arrived on (<c>ws</c> or <c>wss</c>).</param>
/// <param name="Account">The connection's account name from the upgrade's login, or <see langword="null"/>.</param>
/// <param name="Phase">Which step this reports.</param>
/// <param name="Subprotocol">The subprotocol chosen, or empty when none was.</param>
/// <param name="Offered">The names the client offered, for <see cref="WebSocketSubprotocolPhase.Negotiated"/> only; otherwise <see langword="null"/>.</param>
/// <param name="MessageType">The message's type, such as <c>subscribe</c> or <c>SUBSCRIBED</c>; empty for <see cref="WebSocketSubprotocolPhase.Negotiated"/>.</param>
/// <param name="MessageId">The message's id (a subscription or request id), or empty when it has none.</param>
/// <param name="Text">The message's text with credentials redacted; empty for <see cref="WebSocketSubprotocolPhase.Negotiated"/>.</param>
public sealed record WebSocketSubprotocolEvent(
    long? ExchangeId,
    string Scheme,
    string? Account,
    WebSocketSubprotocolPhase Phase,
    string Subprotocol,
    IReadOnlyList<string>? Offered,
    string MessageType,
    string MessageId,
    string Text) : SurlEvent
{
    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme { get; } = Scheme;

    /// <inheritdoc />
    public override string? Account { get; } = Account;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(Account), Account);
        writer.Choice(nameof(Phase), Phase);
        writer.Text(nameof(Subprotocol), Subprotocol);
        writer.TextList(nameof(Offered), Offered);
        writer.Text(nameof(MessageType), MessageType);
        writer.Text(nameof(MessageId), MessageId);
        writer.Text(nameof(Text), Text);
    }
}
