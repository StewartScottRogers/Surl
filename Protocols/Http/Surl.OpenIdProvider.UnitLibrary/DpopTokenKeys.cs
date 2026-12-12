namespace Surl.OpenIdProvider;

/// <summary>
/// The keys a token endpoint answer binds to (RFC 9449 section 5): the access token to the proof's key, and the refresh token to it
/// only for a public client, because a confidential client's refresh token is already sender-constrained by its credentials.
/// </summary>
/// <param name="Access">The thumbprint the access token is bound to, or <see langword="null"/> for a Bearer token.</param>
/// <param name="Refresh">The thumbprint the refresh token is bound to, or <see langword="null"/> for an unbound one.</param>
internal sealed record DpopTokenKeys(string? Access, string? Refresh);
