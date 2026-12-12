namespace Surl.OpenIdProvider;

/// <summary>
/// One client in a snapshot of the client book: no secret, only its SHA-256 (ADR-0211, decision 6).
/// </summary>
/// <param name="Id">The client id.</param>
/// <param name="SecretSha256">The lowercase hexadecimal SHA-256 of the client's secret.</param>
public sealed record OAuth2ClientRecord(string Id, string SecretSha256);
