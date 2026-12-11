namespace Surl.TunnelIp;

/// <summary>The control bits of a TCP header (RFC 9293 section 3.1).</summary>
[Flags]
public enum TcpFlags : byte
{
    /// <summary>No bit set.</summary>
    None = 0,

    /// <summary>FIN: the sender has no more data.</summary>
    Fin = 0x01,

    /// <summary>SYN: synchronize sequence numbers.</summary>
    Syn = 0x02,

    /// <summary>RST: reset the connection.</summary>
    Rst = 0x04,

    /// <summary>PSH: push the data to the reader.</summary>
    Psh = 0x08,

    /// <summary>ACK: the acknowledgement number is valid.</summary>
    Ack = 0x10,

    /// <summary>URG: the urgent pointer is valid; urgent data is not supported and the pointer is ignored.</summary>
    Urg = 0x20,
}
