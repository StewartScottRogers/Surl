namespace Surl.OpenIdProvider;

/// <summary>
/// A user the authorize endpoint accepts (ADR-0211, decision 4): an account and the claims an ID token may carry for it.
/// </summary>
/// <param name="Account">The account name, which is the <c>sub</c> claim.</param>
/// <param name="Claims">The user's claims by name (OpenID Connect Core 1.0 section 5.1).</param>
public sealed record OAuth2User(string Account, IReadOnlyDictionary<string, string> Claims);
