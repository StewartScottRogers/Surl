using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>Where a session sends: the flow of the last datagram that authenticated on it, and that datagram's exchange (the clock, the events and the token).</summary>
/// <param name="Flow">The flow to send on.</param>
/// <param name="Context">The exchange that flow belongs to.</param>
internal sealed record WireGuardReplyPath(IDatagramFlow Flow, ExchangeContext Context);
