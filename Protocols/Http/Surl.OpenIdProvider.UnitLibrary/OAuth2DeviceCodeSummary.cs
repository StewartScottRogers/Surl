namespace Surl.OpenIdProvider;

/// <summary>
/// What the device code book shows of one device code: its user code, which a test needs to approve it, and never the device code.
/// </summary>
/// <param name="UserCode">The user code in its shown form.</param>
/// <param name="ClientId">The client that asked.</param>
/// <param name="Scope">The scope asked for, or <see langword="null"/>.</param>
/// <param name="State">Where the code stands.</param>
/// <param name="Subject">Who approved it, or <see langword="null"/>.</param>
public sealed record OAuth2DeviceCodeSummary(string UserCode, string ClientId, string? Scope, OAuth2DeviceCodeState State, string? Subject);
