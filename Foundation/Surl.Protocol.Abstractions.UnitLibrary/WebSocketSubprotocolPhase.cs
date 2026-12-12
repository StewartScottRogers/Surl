namespace Surl.Protocol.Abstractions;

/// <summary>Which step of a WebSocket subprotocol session a <see cref="WebSocketSubprotocolEvent"/> reports (ADR-0225 decision 5).</summary>
public enum WebSocketSubprotocolPhase
{
    /// <summary>The upgrade chose a subprotocol, or none, from the client's offer.</summary>
    Negotiated,

    /// <summary>The session received a message from the client.</summary>
    ReceivedMessage,

    /// <summary>The session sent a message to the client.</summary>
    SentMessage,
}
