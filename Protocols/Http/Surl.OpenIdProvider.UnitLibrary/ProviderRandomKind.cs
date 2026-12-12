namespace Surl.OpenIdProvider;

/// <summary>
/// What a stream of provider randomness is for; a seeded source keeps one stream per kind, so
/// adding a use never shifts the bytes another use draws (ADR-0211, decision 8).
/// </summary>
public enum ProviderRandomKind
{
    /// <summary>
    /// The value of an access token.
    /// </summary>
    AccessToken,

    /// <summary>
    /// The private scalar of the made signing key.
    /// </summary>
    SigningKey,

    /// <summary>
    /// The <c>jti</c> of a JWT access token.
    /// </summary>
    TokenId,

    /// <summary>
    /// The value of an authorization code.
    /// </summary>
    AuthorizationCode,

    /// <summary>
    /// The value of a device code (RFC 8628 section 3.2).
    /// </summary>
    DeviceCode,

    /// <summary>
    /// The characters of a user code (RFC 8628 section 6.1).
    /// </summary>
    UserCode,

    /// <summary>
    /// The value of a refresh token (RFC 6749 section 6).
    /// </summary>
    RefreshToken,
}
