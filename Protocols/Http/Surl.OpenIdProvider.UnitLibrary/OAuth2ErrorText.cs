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
        _ => "The requested scope is malformed.",
    };
}