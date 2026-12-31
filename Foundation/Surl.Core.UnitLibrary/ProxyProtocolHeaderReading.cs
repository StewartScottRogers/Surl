namespace Surl.Core;

/// <summary>
/// What <see cref="ProxyProtocolHeaderReader"/> found: a header, or why the connection is to be refused.
/// </summary>
/// <param name="Header">The header, or <see langword="null"/> when it was refused.</param>
/// <param name="RefusalReason">
/// <see langword="null"/> when a header was read; otherwise <see cref="MissingReason"/> or
/// <see cref="MalformedReason"/>, neither of which quotes a byte the peer sent.
/// </param>
public sealed record ProxyProtocolHeaderReading(ProxyProtocolHeader? Header, string? RefusalReason)
{
    /// <summary>The first bytes are neither version's signature, or the peer closed before sending any.</summary>
    public const string MissingReason = "proxy-header-missing";

    /// <summary>The header is over-long, cut off by a close, or breaks a rule of ADR-0239, decision 3.</summary>
    public const string MalformedReason = "proxy-header-malformed";

    /// <summary>The header was not complete within the head timeout; the engine, which times the read, gives it.</summary>
    public const string TimedOutReason = "proxy-header-timeout";
}
