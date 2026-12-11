namespace Surl.OpenIdProvider;

/// <summary>
/// The result of presenting a code to the code book.
/// </summary>
public enum OAuth2CodeRedemptionOutcome
{
    /// <summary>
    /// The code is unknown, another client's, or expired.
    /// </summary>
    NotRedeemable,

    /// <summary>
    /// The code had been used before.
    /// </summary>
    Reused,

    /// <summary>
    /// The code was live and is now used.
    /// </summary>
    Redeemed,
}
