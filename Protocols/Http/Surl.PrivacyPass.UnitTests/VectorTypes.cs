namespace Surl.PrivacyPass.UnitTests;

/// <summary>One of RFC 9577 Appendix A.1's challenge and redemption structure vectors; every value is hexadecimal.</summary>
internal sealed record ChallengeStructureVector(string IssuerNameHex, string RedemptionContextHex, string OriginInfoHex, string NonceHex, string TokenKeyIdHex, string TokenAuthenticatorInputHex);

/// <summary>One challenge listed under an RFC 9577 Appendix A.2 header vector.</summary>
internal sealed record HeaderVectorChallenge(string TokenType, string TokenKeyHex, string MaxAge, string TokenChallengeHex);

/// <summary>One RFC 9577 Appendix A.2 vector: the wire <c>WWW-Authenticate</c> value and the values it carries.</summary>
internal sealed record HeaderVector(string WwwAuthenticate, IReadOnlyList<HeaderVectorChallenge> Challenges);

/// <summary>One RFC 9578 Appendix A.2 vector; every value is hexadecimal (the private key is the PEM text in hexadecimal).</summary>
internal sealed record IssuanceVector(string PrivateKeyPemHex, string PublicKeyHex, string TokenChallengeHex, string NonceHex, string BlindHex, string SaltHex, string TokenRequestHex, string TokenResponseHex, string TokenHex);
