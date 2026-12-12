# Surl.Dpop.UnitLibrary

DPoP (RFC 9449) for the HTTP server and the OAuth 2.0 provider, as a horizontal library (ADR-0223). It has no socket and no
file: it takes the `DPoP` field values, the request's method and target, the access token and the clock, and answers.

- `DpopProofChecker.Check` runs RFC 9449 section 4.3's checks in ADR-0223 decision 3's order and returns the key's RFC 7638
  thumbprint, or one named `DpopProofReason` (`proof-missing`, `bad-signature`, `jti-replayed`, ...). It never throws on a
  peer's bytes.
- `DpopReplaySet` remembers the SHA-256 of each accepted `jti` until `iat` plus the window; at its cap a new proof is
  refused (`replay-set-full`) and no old `jti` is evicted. `Clear` forgets them.
- `DpopNonceSource` makes 22-character base64url nonces (16 bytes from `IDpopRandom`), one stream per `DpopNonceLabel`
  (`as`, `rs`); a nonce lives its lifetime on the injected `TimeProvider`. `SeededDpopRandom` is HMAC-SHA256 in counter mode,
  so the same seed gives the same nonces; `CryptographicDpopRandom` is the default. Never `IIdentifierRandom` (ADR-0124).
- `DpopProofPolicy` holds the allowed algorithms (RS256, PS256, ES256) and the `iat` window; an RSA key under 2048 bits is
  `weak-key`.
- Signatures and JWKs come from `Surl.Jose` (the only project referenced); JSON is read with `JsonDocument`, never reflection.
- No static mutable state.
