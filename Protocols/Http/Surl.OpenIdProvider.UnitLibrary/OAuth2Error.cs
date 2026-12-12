namespace Surl.OpenIdProvider;

/// <summary>
/// The error codes of RFC 6749 section 5.2 the token endpoint answers.
/// </summary>
public enum OAuth2Error
{
    /// <summary>
    /// <c>invalid_request</c>: a parameter is missing, repeated or malformed, or both client authentication methods were used.
    /// </summary>
    InvalidRequest,

    /// <summary>
    /// <c>invalid_client</c>: client authentication failed.
    /// </summary>
    InvalidClient,

    /// <summary>
    /// <c>unsupported_grant_type</c>: the grant type is not one the provider serves.
    /// </summary>
    UnsupportedGrantType,

    /// <summary>
    /// <c>invalid_scope</c>: the scope is malformed.
    /// </summary>
    InvalidScope,

    /// <summary>
    /// <c>invalid_grant</c>: the authorization code is wrong, used, expired, another client's or bound to another redirect URI,
    /// or the PKCE verifier does not match.
    /// </summary>
    InvalidGrant,

    /// <summary>
    /// <c>access_denied</c> (section 4.1.2.1): the user did not authenticate as one the provider serves.
    /// </summary>
    AccessDenied,

    /// <summary>
    /// <c>unsupported_response_type</c> (section 4.1.2.1): the authorize request asked for a response type other than <c>code</c>.
    /// </summary>
    UnsupportedResponseType,

    /// <summary>
    /// <c>authorization_pending</c> (RFC 8628 section 3.5): the user has not yet approved or denied the device code.
    /// </summary>
    AuthorizationPending,

    /// <summary>
    /// <c>slow_down</c> (RFC 8628 section 3.5): the client polled faster than the interval.
    /// </summary>
    SlowDown,

    /// <summary>
    /// <c>expired_token</c> (RFC 8628 section 3.5): the device code lived out its time.
    /// </summary>
    ExpiredToken,

    /// <summary>
    /// The <c>DPoP</c> proof sent with a token request is not valid (RFC 9449 section 5).
    /// </summary>
    InvalidDpopProof,

    /// <summary>
    /// The authorization server requires a nonce in the DPoP proof (RFC 9449 section 8).
    /// </summary>
    UseDpopNonce,
}
