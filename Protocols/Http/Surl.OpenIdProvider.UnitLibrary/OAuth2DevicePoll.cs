namespace Surl.OpenIdProvider;

/// <summary>
/// The result of one poll of a device code.
/// </summary>
/// <param name="Outcome">What the poll found.</param>
/// <param name="Subject">Who approved, when <paramref name="Outcome"/> is <see cref="OAuth2DevicePollOutcome.Approved"/>.</param>
/// <param name="Scope">The scope the device request named, when approved.</param>
/// <param name="ApprovedAt">When the approval was made, when approved.</param>
public sealed record OAuth2DevicePoll(OAuth2DevicePollOutcome Outcome, string? Subject, string? Scope, DateTimeOffset? ApprovedAt);
