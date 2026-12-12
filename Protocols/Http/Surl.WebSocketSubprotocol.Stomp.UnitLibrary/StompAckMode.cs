namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>How a subscription's messages are acknowledged (STOMP 1.2, "SUBSCRIBE": the <c>ack</c> header).</summary>
internal enum StompAckMode
{
    /// <summary>The message is acknowledged once it is sent.</summary>
    Auto,

    /// <summary>An <c>ACK</c> or <c>NACK</c> settles the named message and every earlier one of the subscription.</summary>
    Client,

    /// <summary>An <c>ACK</c> or <c>NACK</c> settles the named message alone.</summary>
    ClientIndividual,
}
