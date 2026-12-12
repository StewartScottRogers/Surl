namespace Surl.Extended.Protocol.Masque;

/// <summary>What a request's <c>:path</c> is, against the two URI templates of ADR-0216 decision 3.</summary>
internal enum MasquePathKind
{
    /// <summary>The path fits neither template.</summary>
    OutsideTemplates = 0,

    /// <summary>The path fits the <c>connect-udp</c> template but one of its variables does not parse.</summary>
    MalformedUdpVariable,

    /// <summary>The path fits the <c>connect-udp</c> template and names a target.</summary>
    UdpTarget,

    /// <summary>The path fits the <c>connect-ip</c> template (RFC 9484 section 3) but one of its variables does not parse.</summary>
    MalformedIpVariable,

    /// <summary>The path fits the <c>connect-ip</c> template and names a target and an IP protocol.</summary>
    IpTemplate,
}
