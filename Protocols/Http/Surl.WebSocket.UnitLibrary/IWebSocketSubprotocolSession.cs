namespace Surl.WebSocket;

/// <summary>
/// One connection's conversation in a chosen subprotocol: it answers every complete client data
/// message and, through <see cref="WebSocketSubprotocolContext.Sender"/>, writes server messages.
/// <c>PING</c>, <c>PONG</c> and <c>CLOSE</c> are never seen by it (ADR-0225 decision 2). It is
/// disposed when the connection's exchange ends, before the closing <c>CLOSE</c> is written, and
/// then stops sending; disposing it more than once is harmless. A session whose end changes something it has to store
/// also implements <see cref="IAsyncDisposable"/>: after <see cref="IDisposable.Dispose"/>, the exchange awaits
/// <see cref="IAsyncDisposable.DisposeAsync"/> before it is over, so a stopping server does not cut the store off.
/// </summary>
public interface IWebSocketSubprotocolSession : IDisposable
{
    /// <summary>
    /// Answers one complete client message.
    /// </summary>
    /// <param name="message">The message, its fragments joined.</param>
    /// <param name="cancellationToken">Cancelled when the exchange ends.</param>
    /// <returns>A task that completes when the session has answered.</returns>
    Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Writes any credential in <paramref name="text"/>, a message of this subprotocol, as <c>****</c>
    /// so that the exchange log and the event stream may show it (ADR-0182).
    /// </summary>
    /// <param name="text">A message's text.</param>
    /// <returns>The text safe to log.</returns>
    string RedactMessage(string text);
}
