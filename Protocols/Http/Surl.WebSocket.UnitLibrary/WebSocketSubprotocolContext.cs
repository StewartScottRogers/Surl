using Surl.Protocol.Abstractions;

namespace Surl.WebSocket;

/// <summary>
/// What a subprotocol session is told about its connection (ADR-0225 decision 1).
/// </summary>
/// <param name="TimeProvider">The exchange's injected clock.</param>
/// <param name="Log">The exchange's log.</param>
/// <param name="Events">Where the session publishes events.</param>
/// <param name="ExchangeId">The exchange's id.</param>
/// <param name="ListenUrl">The listen URL that accepted the exchange, as the instance reports it (BL-3000).</param>
/// <param name="Scheme">The scheme the connection arrived on (<c>ws</c> or <c>wss</c>).</param>
/// <param name="Account">The account the upgrade's login named, or <see langword="null"/>.</param>
/// <param name="Sender">Writes server messages to the client.</param>
public sealed record WebSocketSubprotocolContext(
    TimeProvider TimeProvider,
    IExchangeLog Log,
    ISurlEventPublisher Events,
    long ExchangeId,
    string ListenUrl,
    string Scheme,
    string? Account,
    IWebSocketMessageSender Sender);
