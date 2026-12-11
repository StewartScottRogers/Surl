# Surl.Jose.UnitLibrary

Hand-built JOSE for the OpenID Connect provider and the DPoP check (ADR-0211, BL-2624): base64url,
JWS compact serialization signed and verified with RS256, PS256 and ES256, JWK public keys for RSA
and EC P-256, RFC 7638 thumbprints, and `P256PublicPoint` (the public point of a private scalar, so
a seeded provider makes the same key every run; not constant time, a test key only).

- Oracle: RFC 7515, 7517, 7518 and 7638 and their published examples. ES256 is fixed-length R then S.
- Signatures and keys come from `System.Security.Cryptography`; JSON from `Utf8JsonWriter` and
  `JsonDocument`, never reflection, so the library stays AOT-compatible.
- `Jws.Verify` never throws on a peer's token: it answers a `JwsOutcome`, and returns the payload
  only for `Valid`. `alg: none`, unknown algorithms, a `crit` header and a key of the wrong kind are refused.
- It references no other Surl project.
