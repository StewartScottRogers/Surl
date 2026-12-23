namespace Surl.WebSocket;

/// <summary>
/// What became of a message handed to <see cref="IWebSocketMessageSender"/>.
/// </summary>
public enum WebSocketSendOutcome
{
    /// <summary>
    /// The connection did not take the whole message: a close was decided, or the server's half of the connection had ended,
    /// before every frame was written. The client cannot have the message; a long one may have gone out in part.
    /// </summary>
    NotTakenWhole,

    /// <summary>
    /// Every frame of the message was written to the connection. This is not the client saying it received them.
    /// </summary>
    TakenWhole,
}
