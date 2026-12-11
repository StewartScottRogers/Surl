namespace Surl.TunnelIp;

/// <summary>The answer of <see cref="IcmpMessages.AnswerEcho"/>.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="Reply">The ICMP echo reply when <paramref name="Outcome"/> is <see cref="IcmpEchoOutcome.EchoReply"/>, otherwise null.</param>
public readonly record struct IcmpEchoAnswer(IcmpEchoOutcome Outcome, byte[]? Reply);
