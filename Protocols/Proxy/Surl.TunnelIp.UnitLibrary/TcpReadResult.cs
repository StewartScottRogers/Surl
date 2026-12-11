namespace Surl.TunnelIp;

/// <summary>The answer of <see cref="TcpSegmentReader.Read"/>.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="Segment">The segment when <paramref name="Outcome"/> is <see cref="TcpReadOutcome.Accepted"/>, otherwise null.</param>
public readonly record struct TcpReadResult(TcpReadOutcome Outcome, TcpSegment? Segment);
