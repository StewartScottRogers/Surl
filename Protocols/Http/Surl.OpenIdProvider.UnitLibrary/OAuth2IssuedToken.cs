namespace Surl.OpenIdProvider;

/// <summary>
/// A token as it was issued, the only moment its value is known to the book.
/// </summary>
/// <param name="Id">The token's id in the book, safe to publish (never the value).</param>
/// <param name="Value">The token's value, which the book keeps only as a SHA-256.</param>
/// <param name="ClientId">The client the token was issued to.</param>
/// <param name="Subject">Who the token stands for: the client id for a client credentials token.</param>
/// <param name="Scope">The scope granted, or <see langword="null"/> when none was asked.</param>
/// <param name="ExpiresInSeconds">The token's lifetime in whole seconds.</param>
/// <param name="KeyThumbprint">The thumbprint of the DPoP key the token is bound to, or <see langword="null"/> for a Bearer token.</param>
public sealed record OAuth2IssuedToken(string Id, string Value, string ClientId, string Subject, string? Scope, int ExpiresInSeconds, string? KeyThumbprint = null);
