namespace Surl.WebSocket;

/// <summary>
/// How a subprotocol session sends a message to the client of its connection, and ends the connection (ADR-0225 decision 1).
/// </summary>
/// <remarks>
/// A session may call either member from any thread, at any time while it lives: sends are written one at a time, and
/// nothing is written once a close is decided.
/// </remarks>
public interface IWebSocketMessageSender
{
    /// <summary>
    /// Sends <paramref name="text"/> as one text message, split into frames as the server splits every message; the write ends with the exchange.
    /// A message sent after a close was decided is dropped.
    /// </summary>
    /// <param name="text">The message's text.</param>
    /// <returns>A task that completes when the message is written.</returns>
    Task SendTextAsync(string text);

    /// <summary>
    /// Decides that the connection ends with a <c>CLOSE</c> carrying <paramref name="closeCode"/> and <paramref name="reason"/>, which
    /// is how a subprotocol ends a session on the client's protocol violation (ADR-0225 decision 2). The first close decided stands;
    /// a later call is ignored. The exchange stops answering client messages and writes the <c>CLOSE</c>.
    /// </summary>
    /// <param name="closeCode">The status code; it must be allowed on the wire (RFC 6455 section 7.4), as 3000 to 4999 is.</param>
    /// <param name="reason">The reason, at most 123 bytes as UTF-8.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="closeCode"/> is not allowed on the wire.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is over 123 bytes as UTF-8.</exception>
    void Close(ushort closeCode, string reason);
}
