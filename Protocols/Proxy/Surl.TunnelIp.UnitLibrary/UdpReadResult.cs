namespace Surl.TunnelIp;

/// <summary>The answer of <see cref="UdpDatagramReader.Read"/>.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="Datagram">The datagram when <paramref name="Outcome"/> is <see cref="UdpReadOutcome.Accepted"/>, otherwise null.</param>
public readonly record struct UdpReadResult(UdpReadOutcome Outcome, UdpDatagram? Datagram);
