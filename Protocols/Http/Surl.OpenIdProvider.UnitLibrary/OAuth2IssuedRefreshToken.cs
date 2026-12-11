namespace Surl.OpenIdProvider;

/// <summary>
/// A refresh token as it was issued, the only moment its value is known to the book.
/// </summary>
/// <param name="Id">The refresh token's id in the book, safe to publish (never the value).</param>
/// <param name="Value">The value the client presents, which the book keeps only as a SHA-256.</param>
public sealed record OAuth2IssuedRefreshToken(string Id, string Value);
