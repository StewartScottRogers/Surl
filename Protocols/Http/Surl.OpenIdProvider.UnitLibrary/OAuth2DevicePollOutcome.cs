namespace Surl.OpenIdProvider;

/// <summary>
/// What a poll of a device code found (RFC 8628 section 3.5).
/// </summary>
public enum OAuth2DevicePollOutcome
{
    /// <summary>
    /// No such device code for this client, or its tokens were already issued: <c>invalid_grant</c>.
    /// </summary>
    Unknown,

    /// <summary>
    /// Not yet approved or denied: <c>authorization_pending</c>.
    /// </summary>
    Pending,

    /// <summary>
    /// Polled faster than the interval: <c>slow_down</c>, and the interval has grown.
    /// </summary>
    SlowDown,

    /// <summary>
    /// The user denied the request: <c>access_denied</c>.
    /// </summary>
    Denied,

    /// <summary>
    /// The code lived out its time: <c>expired_token</c>.
    /// </summary>
    Expired,

    /// <summary>
    /// The user approved the request and this poll is the one that takes the tokens.
    /// </summary>
    Approved,
}
