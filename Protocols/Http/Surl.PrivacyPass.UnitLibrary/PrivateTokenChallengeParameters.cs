namespace Surl.PrivacyPass;

/// <summary>One <c>PrivateToken</c> challenge read from a <c>WWW-Authenticate</c> field (RFC 9577 section 2.1.2).</summary>
/// <param name="ChallengeBytes">The decoded <c>challenge</c> parameter, a <c>TokenChallenge</c> not yet parsed (its type may be one the reader does not know).</param>
/// <param name="TokenKey">The decoded <c>token-key</c> parameter, or null when absent or unreadable.</param>
/// <param name="MaxAgeSeconds">The <c>max-age</c> parameter, or null when absent or not a non-negative integer.</param>
public sealed record PrivateTokenChallengeParameters(byte[] ChallengeBytes, byte[]? TokenKey, int? MaxAgeSeconds);
