namespace Surl.TunnelIp;

/// <summary>What answering an ICMP message found (RFC 792).</summary>
public enum IcmpEchoOutcome
{
    /// <summary>An echo request; the answer holds the echo reply.</summary>
    EchoReply,

    /// <summary>Fewer than the 8 bytes of an echo message.</summary>
    Truncated,

    /// <summary>The checksum is wrong (RFC 1071).</summary>
    BadChecksum,

    /// <summary>A message that is not an echo request with code 0; it gets no answer.</summary>
    NotAnEchoRequest,
}
