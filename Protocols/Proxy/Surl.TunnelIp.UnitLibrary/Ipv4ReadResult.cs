namespace Surl.TunnelIp;

/// <summary>The answer of <see cref="Ipv4PacketReader.Read"/>.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="Packet">The packet when <paramref name="Outcome"/> is <see cref="Ipv4ReadOutcome.Accepted"/>, otherwise null.</param>
public readonly record struct Ipv4ReadResult(Ipv4ReadOutcome Outcome, Ipv4Packet? Packet);
