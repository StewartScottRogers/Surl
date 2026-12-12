namespace Surl.Extended.Protocol.Masque;

/// <summary>A request path classified by <see cref="MasqueUriTemplates.Classify"/>.</summary>
/// <param name="Kind">What the path is.</param>
/// <param name="Host">The percent-decoded <c>target_host</c> of a <see cref="MasquePathKind.UdpTarget"/>; empty for any other kind.</param>
/// <param name="Port">The <c>target_port</c> of a <see cref="MasquePathKind.UdpTarget"/>; 0 for any other kind.</param>
internal sealed record MasquePathClass(MasquePathKind Kind, string Host, int Port)
{
    /// <summary>The path fits neither template.</summary>
    public static MasquePathClass Outside { get; } = new(MasquePathKind.OutsideTemplates, string.Empty, 0);

    /// <summary>The path fits the <c>connect-udp</c> template with a variable that does not parse.</summary>
    public static MasquePathClass MalformedUdp { get; } = new(MasquePathKind.MalformedUdpVariable, string.Empty, 0);

    /// <summary>The path fits the <c>connect-ip</c> template.</summary>
    public static MasquePathClass Ip { get; } = new(MasquePathKind.IpTemplate, string.Empty, 0);

    /// <summary>The target as an event names it: <c>host:port</c>, an IPv6 literal in brackets; empty when the path names none.</summary>
    public string TargetText => Kind != MasquePathKind.UdpTarget ? string.Empty : Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]:{Port}" : $"{Host}:{Port}";
}
