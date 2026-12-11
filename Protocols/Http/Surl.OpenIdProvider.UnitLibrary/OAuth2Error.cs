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
}