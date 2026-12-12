namespace Surl.OpenIdProvider;

/// <summary>
/// The fixed code and fixed description an error answer carries (ADR-0211, decision 3; NFR-019). Nothing
/// of the request ever enters them: no client id, secret, scope or exception text.
/// </summary>
public static class OAuth2ErrorText
{
    /// <summary>
    /// The <c>error</c> value of RFC 6749 section 5.2 for an error.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>The code.</returns>
    public static string Code(OAuth2Error error) => error switch
    {
        OAuth2Error.InvalidRequest => "invalid_request",
        OAuth2Error.InvalidClient => "invalid_client",
        OAuth2Error.UnsupportedGrantType => "unsupported_grant_type",
        OAuth2Error.InvalidGrant => "invalid_grant",
        OAuth2Error.AccessDenied => "access_denied",
        OAuth2Error.UnsupportedResponseType => "unsupported_response_type",
        OAuth2Error.AuthorizationPending => "authorization_pending",
        OAuth2Error.SlowDown => "slow_down",
        OAuth2Error.ExpiredToken => "expired_token",
        OAuth2Error.InvalidDpopProof => "invalid_dpop_proof",
        OAuth2Error.UseDpopNonce => "use_dpop_nonce",
        _ => "invalid_scope",
    };

    /// <summary>
    /// The <c>error_description</c> for an error, one constant per code.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>The description.</returns>
    public static string Description(OAuth2Error error) => error switch
    {
        OAuth2Error.InvalidRequest => "The request is missing a parameter, repeats one, or is otherwise malformed.",
        OAuth2Error.InvalidClient => "Client authentication failed.",
        OAuth2Error.UnsupportedGrantType => "The grant type is not supported by this server.",
        OAuth2Error.InvalidGrant => "The authorization grant is invalid, expired, revoked or does not match the request.",
        OAuth2Error.AccessDenied => "The resource owner denied the request.",
        OAuth2Error.UnsupportedResponseType => "The response type is not supported by this server.",
        OAuth2Error.AuthorizationPending => "The user has not yet approved or denied the request.",
        OAuth2Error.SlowDown => "The client polled faster than the interval; wait longer between polls.",
        OAuth2Error.ExpiredToken => "The device code has expired.",
        OAuth2Error.InvalidDpopProof => "The DPoP proof is missing, repeated or not valid for this request.",
        OAuth2Error.UseDpopNonce => "The authorization server requires the nonce it supplies in the DPoP proof.",
        _ => "The requested scope is malformed.",
    };
}
