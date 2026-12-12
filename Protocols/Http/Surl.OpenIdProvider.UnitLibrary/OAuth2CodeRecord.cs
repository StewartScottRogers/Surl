namespace Surl.OpenIdProvider;

/// <summary>
/// One authorization code in a snapshot of the code book: no value, only its SHA-256, and what remains of its lifetime rather than
/// an absolute time, so a restore in a later run is still alive (ADR-0211, decision 6). A <c>plain</c> PKCE challenge is held as the
/// S256 of the verifier, so the record never holds a verifier.
/// </summary>
/// <param name="Id">The code's id.</param>
/// <param name="ValueSha256">The lowercase hexadecimal SHA-256 of the code's value.</param>
/// <param name="Issue">What the code is bound to.</param>
/// <param name="RemainingSeconds">Whole seconds of lifetime left, zero when expired.</param>
/// <param name="IsUsed">Whether the code was presented once.</param>
/// <param name="TokenIds">The ids of the tokens the code made, which a reuse revokes.</param>
public sealed record OAuth2CodeRecord(
    string Id,
    string ValueSha256,
    OAuth2CodeIssue Issue,
    int RemainingSeconds,
    bool IsUsed,
    IReadOnlyList<string> TokenIds);
