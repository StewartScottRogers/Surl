namespace Surl.Cli;

/// <summary>
/// One <c>--oauth2-user</c> (ADR-0211 decision 4): an account of the account book that is a user of the OpenID Connect
/// provider, with the profile claims its ID tokens carry.
/// </summary>
/// <param name="Account">The account name; it is the token's <c>sub</c>. Whether the account exists is checked at start.</param>
/// <param name="Claims">The claims given, by name, never <c>sub</c>.</param>
public sealed record OAuth2UserDefinition(string Account, IReadOnlyDictionary<string, string> Claims);
