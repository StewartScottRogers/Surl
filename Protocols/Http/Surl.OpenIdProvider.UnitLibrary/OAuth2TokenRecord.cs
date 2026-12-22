namespace Surl.OpenIdProvider;

/// <summary>
/// One token in a snapshot of the token book: no value, only its SHA-256, and what remains of its
/// lifetime rather than an absolute time, so a restore in a later run is still alive (ADR-0211,
/// decision 6).
/// </summary>
/// <param name="Id">The token's id.</param>
/// <param name="ValueSha256">The lowercase hexadecimal SHA-256 of the token's value.</param>
/// <param name="ClientId">The client the token was issued to.</param>
/// <param name="Subject">Who the token stands for.</param>
/// <param name="Scope">The scope granted, or <see langword="null"/>.</param>
/// <param name="RemainingSeconds">Whole seconds of lifetime left, zero when expired.</param>
/// <param name="IsRevoked">Whether the token was revoked.</param>
/// <param name="KeyThumbprint">The thumbprint of the DPoP key the token is bound to, or <see langword="null"/>.</param>
public sealed record OAuth2TokenRecord(
    string Id,
    string ValueSha256,
    string ClientId,
    string Subject,
    string? Scope,
    int RemainingSeconds,
    bool IsRevoked,
    string? KeyThumbprint = null);
