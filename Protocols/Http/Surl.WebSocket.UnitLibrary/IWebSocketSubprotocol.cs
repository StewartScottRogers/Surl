namespace Surl.WebSocket;

/// <summary>
/// A WebSocket subprotocol a server speaks, named in <c>Sec-WebSocket-Protocol</c> (RFC 6455
/// sections 1.9 and 4.2.2; ADR-0225 decision 1). A new subprotocol is a new class registered in a
/// <see cref="WebSocketSubprotocolSet"/>, never a branch on its name.
/// </summary>
public interface IWebSocketSubprotocol
{
    /// <summary>
    /// The exact token the client offers and the <c>101</c> names, compared by ordinal equality.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Starts the session of one connection that chose this subprotocol.
    /// </summary>
    /// <param name="context">What the session is told about its connection.</param>
    /// <returns>The session, used by that connection alone.</returns>
    IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context);
}
