namespace Surl.OpenIdProvider;

/// <summary>
/// What an approval or a denial of a user code found.
/// </summary>
public enum OAuth2DeviceDecisionOutcome
{
    /// <summary>
    /// The decision was recorded.
    /// </summary>
    Recorded,

    /// <summary>
    /// No device code has this user code.
    /// </summary>
    UnknownUserCode,

    /// <summary>
    /// The code was already decided, collected or expired.
    /// </summary>
    NotPending,
}
