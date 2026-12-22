namespace Surl.Extended.Protocol.WireGuard;

/// <summary>The limits and timers of whitepaper section 6 (and 5.4.7) a peer that only answers handshakes needs. It never starts one, so the rekey timers are a client's.</summary>
internal static class WireGuardLimits
{
    /// <summary>A session's keys are not used past this age (<c>REJECT_AFTER_TIME</c>).</summary>
    public static readonly TimeSpan RejectAfterTime = TimeSpan.FromSeconds(180);

    /// <summary>How long a peer that received data and has sent nothing waits before it sends a keepalive (whitepaper section 6.5, <c>KEEPALIVE_TIMEOUT</c>).</summary>
    public static readonly TimeSpan KeepaliveTimeout = TimeSpan.FromSeconds(10);

    /// <summary>A session's keys are not used past this many messages: 2^64 - 2^13 - 1 (<c>REJECT_AFTER_MESSAGES</c>).</summary>
    public const ulong RejectAfterMessages = ulong.MaxValue - (1UL << 13);

    /// <summary>The number of counters the replay window remembers: 2^13.</summary>
    public const int ReplayWindowSize = 1 << 13;

    /// <summary>How long a cookie secret lives before a new one replaces it (whitepaper section 5.4.7).</summary>
    public static readonly TimeSpan CookieSecretLifetime = TimeSpan.FromSeconds(120);

    /// <summary>The span the peer counts initiations over to say whether it is under load (ADR-0219 decision 2).</summary>
    public static readonly TimeSpan LoadSpan = TimeSpan.FromSeconds(1);

    /// <summary>More initiations than this inside <see cref="LoadSpan"/> put the peer under load (ADR-0219 decision 2).</summary>
    public const int UnderLoadInitiations = 16;
}
