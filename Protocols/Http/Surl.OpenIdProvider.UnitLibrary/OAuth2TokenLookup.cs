namespace Surl.OpenIdProvider;

/// <summary>
/// What the token book knows of a token value.
/// </summary>
/// <param name="State">Whether the token is live, expired, revoked or unknown.</param>
/// <param name="Principal">Who the token stands for, or <see langword="null"/> when the book has never held it.</param>
public sealed record OAuth2TokenLookup(OAuth2TokenState State, OAuth2Principal? Principal);
