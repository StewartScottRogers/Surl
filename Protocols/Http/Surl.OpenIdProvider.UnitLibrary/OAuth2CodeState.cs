namespace Surl.OpenIdProvider;

/// <summary>
/// Where an authorization code stands (RFC 6749 section 4.1.2).
/// </summary>
public enum OAuth2CodeState
{
    /// <summary>
    /// Issued, not yet exchanged, and inside its lifetime.
    /// </summary>
    Pending,

    /// <summary>
    /// Exchanged once (rightly or wrongly); a code is single use.
    /// </summary>
    Used,

    /// <summary>
    /// Never exchanged and past its lifetime on the injected clock.
    /// </summary>
    Expired,
}
