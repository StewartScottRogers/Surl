namespace Surl.OpenIdProvider;

/// <summary>
/// What redeeming a code found.
/// </summary>
/// <param name="Outcome">Whether the code was redeemed, was reused, or is not redeemable by this client.</param>
/// <param name="Code">What the code was bound to; only for <see cref="OAuth2CodeRedemptionOutcome.Redeemed"/>.</param>
/// <param name="CodeId">The code's id; for <see cref="OAuth2CodeRedemptionOutcome.Redeemed"/> and <see cref="OAuth2CodeRedemptionOutcome.Reused"/>.</param>
/// <param name="TokenIdsToRevoke">The tokens a reused code had made, which RFC 6749 section 4.1.2 says to revoke.</param>
public sealed record OAuth2CodeRedemption(
    OAuth2CodeRedemptionOutcome Outcome,
    OAuth2CodeIssue? Code,
    string? CodeId,
    IReadOnlyList<string> TokenIdsToRevoke);
