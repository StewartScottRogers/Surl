namespace Surl.OpenIdProvider;

/// <summary>
/// A device code just issued (RFC 8628 section 3.2), with the one chance to see its value.
/// </summary>
/// <param name="DeviceCode">The device code the client polls with; never shown again.</param>
/// <param name="UserCode">The user code in its shown form, such as <c>WDJB-MJHT</c>.</param>
/// <param name="ExpiresInSeconds">How long the codes live.</param>
/// <param name="IntervalSeconds">The least number of seconds the client waits between polls.</param>
public sealed record OAuth2IssuedDeviceCode(string DeviceCode, string UserCode, int ExpiresInSeconds, int IntervalSeconds);
