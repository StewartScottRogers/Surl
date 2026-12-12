namespace Surl.TunnelIp;

/// <summary>The answer of <see cref="Ipv6PacketReader.Read"/>.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="Packet">The packet when <paramref name="Outcome"/> is <see cref="Ipv6ReadOutcome.Accepted"/>, otherwise null.</param>
public readonly record struct Ipv6ReadResult(Ipv6ReadOutcome Outcome, Ipv6Packet? Packet);
