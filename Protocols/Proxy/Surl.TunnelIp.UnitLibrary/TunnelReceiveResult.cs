namespace Surl.TunnelIp;

/// <summary>The answer of <see cref="TunnelEndpoint.Receive"/>.</summary>
/// <param name="Outcome">What the endpoint did.</param>
/// <param name="Ipv4Outcome">What reading the IPv4 header found; <see cref="Ipv4ReadOutcome.Accepted"/> unless <paramref name="Outcome"/> is <see cref="TunnelReceiveOutcome.Ipv4Rejected"/>.</param>
public readonly record struct TunnelReceiveResult(TunnelReceiveOutcome Outcome, Ipv4ReadOutcome Ipv4Outcome);
