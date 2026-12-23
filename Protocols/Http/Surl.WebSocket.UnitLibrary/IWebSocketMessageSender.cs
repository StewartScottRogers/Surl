namespace Surl.WebSocket;

/// <summary>
/// How a subprotocol session sends a message to the client of its connection, and ends the connection (ADR-0225 decision 1).
/// </summary>
/// <remarks>
/// A session may call either member from any thread, at any time while it lives: sends are written one at a time, and
/// no message frame is written once a close is decided. A close can be decided by the exchange itself (the client's
/// <c>CLOSE</c>, a protocol error, <c>--max-message</c>) without the session knowing, so a session that acts on a message
/// having been sent must act on the send's <see cref="WebSocketSendOutcome"/>, never on the send having completed.
/// </remarks>
public interface IWebSocketMessageSender
{
    /// <summary>
    /// Sends <paramref name="text"/> as one text message, split into frames as the server splits every message; the write ends with the exchange.
    /// Frames not yet written when a close is decided, or when the server's half of the connection has ended, are dropped.
    /// </summary>
    /// <param name="text">The message's text.</param>
    /// <returns>
    /// <see cref="WebSocketSendOutcome.TakenWhole"/> once every frame is written;
    /// <see cref="WebSocketSendOutcome.NotTakenWhole"/> when any frame was dropped. A write that fails or is cancelled
    /// throws instead, and the message is then not to be taken for sent either.
    /// </returns>
    Task<WebSocketSendOutcome> SendTextAsync(string text);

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
