# Surl.Cryptography.BlindRsa.UnitLibrary

RSA blind signatures, RFC 9474 (RSABSSA), hand-built for the Privacy Pass issuer and origin (ADR-0224, BL-2746). All four
named variants are here as `BlindRsaVariant` values (salt length 48 or 0, identity or randomized preparation); the Privacy Pass
token type 2 uses `Sha384PssDeterministic`.

- Client: `BlindRsaClient.Prepare`, `Blind` (a random source, or a chosen salt and blinding inverse to reproduce a vector) and `Finalize`.
- Signer: `BlindRsaServer.BlindSign`, which checks `s^e = m` as RFC 9474 section 4.3 requires and throws `CryptographicException` ("signing failure") rather than return a faulty signature.
- `BlindRsaVerifier.Verify`: the RSASSA-PSS check of a finished signature.
- `BlindRsaKeyGenerator.Generate`: a Miller-Rabin prime search over an `IRandomByteSource`, so `SeededRandomByteSource` gives the same key for the same seed bytes (for `--privacy-pass-seed`). Exponent 65537.
- Randomness always comes in as an `IRandomByteSource` (`SystemRandomByteSource` in production). No static mutable state.

Raw RSA is `System.Numerics.BigInteger.ModPow` in the CRT form; EMSA-PSS and MGF1 are written here over the BCL's `SHA384`.
It references nothing (ProtocolIsolationTests row). Tested against RFC 9474 Appendix A.1 to A.4, copied from the RFC text.
Not constant-time: `BigInteger` is not, so use it for tests and stand-in servers, not to protect a production key.
