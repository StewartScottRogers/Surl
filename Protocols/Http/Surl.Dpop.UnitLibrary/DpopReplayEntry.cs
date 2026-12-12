namespace Surl.Dpop;

/// <summary>One remembered proof, as the <c>dpop</c> store lists it: never the <c>jti</c> itself.</summary>
/// <param name="JtiHash">The SHA-256 of the <c>jti</c>, as upper-case hexadecimal.</param>
/// <param name="ExpiresAt">When the entry may be forgotten.</param>
/// <param name="Thumbprint">The RFC 7638 thumbprint of the key that signed the proof; empty when the caller gave none.</param>
public sealed record DpopReplayEntry(string JtiHash, DateTimeOffset ExpiresAt, string Thumbprint);
