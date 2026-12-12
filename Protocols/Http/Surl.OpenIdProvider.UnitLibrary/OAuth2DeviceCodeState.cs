namespace Surl.OpenIdProvider;

/// <summary>
/// Where a device code stands, as the book lists it.
/// </summary>
public enum OAuth2DeviceCodeState
{
    /// <summary>
    /// Waiting for a test to approve or deny it.
    /// </summary>
    Pending,

    /// <summary>
    /// Approved; the client has not yet collected its tokens.
    /// </summary>
    Approved,

    /// <summary>
    /// Denied.
    /// </summary>
    Denied,

    /// <summary>
    /// Approved and its tokens collected.
    /// </summary>
    Used,

    /// <summary>
    /// Lived out its time without a decision or collection.
    /// </summary>
    Expired,
}
