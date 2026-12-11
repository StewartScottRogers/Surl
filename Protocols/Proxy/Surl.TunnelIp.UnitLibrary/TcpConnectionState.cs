namespace Surl.TunnelIp;

/// <summary>A connection's state in the diagram of RFC 9293 section 3.3.2, as far as a passive-open stack uses it.</summary>
internal enum TcpConnectionState
{
    /// <summary>A SYN arrived and the SYN-ACK was sent; the final ACK has not.</summary>
    SynReceived,

    /// <summary>The handshake is done; data flows both ways.</summary>
    Established,

    /// <summary>The peer sent FIN; this side may still write.</summary>
    CloseWait,

    /// <summary>This side sent FIN first and waits for its acknowledgement.</summary>
    FinWait1,

    /// <summary>The FIN was acknowledged; this side waits for the peer's FIN.</summary>
    FinWait2,

    /// <summary>Both sides sent FIN at once; this side waits for the acknowledgement of its own.</summary>
    Closing,

    /// <summary>The peer's FIN came first and this side sent its FIN; it waits for the acknowledgement.</summary>
    LastAck,

    /// <summary>Both directions are closed; the connection waits out the TIME-WAIT length.</summary>
    TimeWait,

    /// <summary>The connection is over and no longer in the table.</summary>
    Closed,
}
