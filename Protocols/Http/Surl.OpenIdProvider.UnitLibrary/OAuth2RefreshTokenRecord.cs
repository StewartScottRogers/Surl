namespace Surl.OpenIdProvider;

/// <summary>
/// One refresh token in a snapshot of the refresh token book: no value, only its SHA-256, and what remains of its lifetime rather
/// than an absolute time, so a restore in a later run is still alive (ADR-0211, decision 6).
/// </summary>
/// <param name="Id">The refresh token's id.</param>
/// <param name="ValueSha256">The lowercase hexadecimal SHA-256 of the refresh token's value.</param>
/// <param name="ClientId">The client the refresh token is for.</param>
/// <param name="Subject">Who the refresh token stands for.</param>
/// <param name="Scope">The scope granted, or <see langword="null"/>.</param>
/// <param name="RemainingSeconds">Whole seconds of lifetime left, zero when expired.</param>
/// <param name="IsSpentOrRevoked">Whether the refresh token was redeemed or revoked.</param>
/// <param name="KeyThumbprint">The thumbprint of the DPoP key a public client's refresh token is bound to (RFC 9449 section 5), or <see langword="null"/>.</param>
public sealed record OAuth2RefreshTokenRecord(
    string Id,
    string ValueSha256,
    string ClientId,
    string Subject,
    string? Scope,
    int RemainingSeconds,
    bool IsSpentOrRevoked,
    string? KeyThumbprint = null);
