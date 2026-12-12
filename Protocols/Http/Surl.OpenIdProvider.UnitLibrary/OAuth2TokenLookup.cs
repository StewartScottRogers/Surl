namespace Surl.OpenIdProvider;

/// <summary>
/// What the token book knows of a token value.
/// </summary>
/// <param name="State">Whether the token is live, expired, revoked or unknown.</param>
/// <param name="Principal">Who the token stands for, or <see langword="null"/> when the book has never held it.</param>
/// <param name="KeyThumbprint">The RFC 7638 thumbprint of the DPoP key the token is bound to (RFC 9449 section 6.1), or <see langword="null"/> for an unbound token.</param>
public sealed record OAuth2TokenLookup(OAuth2TokenState State, OAuth2Principal? Principal, string? KeyThumbprint = null);
