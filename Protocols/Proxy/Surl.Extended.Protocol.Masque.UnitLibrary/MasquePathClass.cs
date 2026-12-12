namespace Surl.Extended.Protocol.Masque;

/// <summary>A request path classified by <see cref="MasqueUriTemplates.Classify"/>.</summary>
/// <param name="Kind">What the path is.</param>
/// <param name="Host">
/// The percent-decoded <c>target_host</c> of a <see cref="MasquePathKind.UdpTarget"/>, or the <c>target</c> of a
/// <see cref="MasquePathKind.IpTemplate"/> (<c>*</c>, an IP literal or a DNS name); empty for any other kind.
/// </param>
/// <param name="Port">
/// The <c>target_port</c> of a <see cref="MasquePathKind.UdpTarget"/>; the <c>ipproto</c> of a <see cref="MasquePathKind.IpTemplate"/>
/// (<see cref="AnyIpProtocol"/> for <c>*</c>); 0 for any other kind.
/// </param>
internal sealed record MasquePathClass(MasquePathKind Kind, string Host, int Port)
{
    /// <summary>The <see cref="Port"/> of a <c>connect-ip</c> path whose <c>ipproto</c> is <c>*</c>.</summary>
    public const int AnyIpProtocol = -1;

    /// <summary>The path fits neither template.</summary>
    public static MasquePathClass Outside { get; } = new(MasquePathKind.OutsideTemplates, string.Empty, 0);

    /// <summary>The path fits the <c>connect-udp</c> template with a variable that does not parse.</summary>
    public static MasquePathClass MalformedUdp { get; } = new(MasquePathKind.MalformedUdpVariable, string.Empty, 0);

    /// <summary>The path fits the <c>connect-ip</c> template with a variable that does not parse.</summary>
    public static MasquePathClass MalformedIp { get; } = new(MasquePathKind.MalformedIpVariable, string.Empty, 0);

    /// <summary>
    /// The target as an event names it: <c>host:port</c> for <c>connect-udp</c>, an IPv6 literal in brackets; <c>target protocol</c>
    /// for <c>connect-ip</c>, <c>any</c> for <c>*</c>; empty when the path names none.
    /// </summary>
    public string TargetText => Kind switch
    {
        MasquePathKind.UdpTarget => Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]:{Port}" : $"{Host}:{Port}",
        MasquePathKind.IpTemplate => $"{Host} {(Port == AnyIpProtocol ? "any" : Port.ToString(System.Globalization.CultureInfo.InvariantCulture))}",
        _ => string.Empty,
    };
}
