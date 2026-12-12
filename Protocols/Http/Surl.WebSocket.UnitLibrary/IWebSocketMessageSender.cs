namespace Surl.WebSocket;

/// <summary>
/// How a subprotocol session sends a message to the client of its connection (ADR-0225 decision 1).
/// </summary>
public interface IWebSocketMessageSender
{
    /// <summary>
    /// Sends <paramref name="text"/> as one text message, split into frames as the server splits every message; the write ends with the exchange.
    /// </summary>
    /// <param name="text">The message's text.</param>
    /// <returns>A task that completes when the message is written.</returns>
    Task SendTextAsync(string text);
}
