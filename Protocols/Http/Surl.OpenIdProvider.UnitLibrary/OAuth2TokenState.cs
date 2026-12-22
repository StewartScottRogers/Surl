namespace Surl.OpenIdProvider;

/// <summary>
/// What the token book says of a token value.
/// </summary>
public enum OAuth2TokenState
{
    /// <summary>
    /// The book has never held the token.
    /// </summary>
    Unknown,

    /// <summary>
    /// The token is in the book, unrevoked, and the clock has not reached its expiry.
    /// </summary>
    Live,

    /// <summary>
    /// The clock has reached the token's expiry.
    /// </summary>
    Expired,

    /// <summary>
    /// The token was revoked.
    /// </summary>
    Revoked,
}
