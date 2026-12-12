# Surl.PrivacyPass.UnitLibrary

Privacy Pass token type 2 ("Blind RSA, 2048-bit"): the encodings of RFC 9577 and RFC 9578, the origin's token checks and a
client side for tests (ADR-0224, BL-2747). It has no socket and no HTTP types; the issuer and origin handlers are
`Surl.Protocol.Http.UnitLibrary`'s (BL-2748, BL-2749). It references `Surl.Cryptography.BlindRsa.UnitLibrary` only.

- `TokenChallenge` (RFC 9577 section 2.1.1) and `TokenChallengeBuilder.TryBuild`, a function of issuer name, path and host with no
  randomness: `redemption_context` is the SHA-256 of the path, `origin_info` the lower-cased host with its port.
- `Token` (354 bytes), `TokenRequest` (259), `TokenResponse` (256); `TokenKey`, the 342-byte RSASSA-PSS SubjectPublicKeyInfo
  (exponent 65537 only) and its key ID, the SHA-256 of that encoding.
- `PrivateTokenHeaders`: `WWW-Authenticate: PrivateToken challenge="...", token-key="..."` and `Authorization: PrivateToken
  token="..."`, base64url written with padding and read with or without; the reader skips other schemes and unknown parameters.
- `IssuerDirectory`: the RFC 9578 section 4 JSON, written with `Utf8JsonWriter`, read with `JsonDocument`.
- `TokenIssuer.Issue` and `PrivacyPassTokenChecker.Check` return named results (`IssuanceFault`, `TokenCheckResult`), never
  exceptions on a peer's bytes. RFC 9578 section 6.2 answers every issuance fault with HTTP 422 (ADR-0224 said 400; corrected in its Log).
- `PrivacyPassTokenRequester` is the client: `BeginIssuance`, then `TryFinishIssuance`. `IPrivacyPassRandom` has a
  cryptographic and a seeded implementation (HMAC-SHA256 in counter mode over seed and label), never `IIdentifierRandom`.
- Every length is bounded before it is read. No static mutable state. RFC test vectors are in `RfcVectors.cs` of the tests,
  copied from the RFC text by script, not retyped.
