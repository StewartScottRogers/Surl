# Surl.Cryptography.Voprf.UnitLibrary

The verifiable oblivious pseudorandom function of RFC 9497, mode VOPRF (0x01), ciphersuite `P384-SHA384`, hand-built for Privacy Pass
token type 1 (ADR-0224, BL-2811). The OPRF (0x00) and POPRF (0x02) modes are not built here.

- `VoprfP384Sha384` is the whole public surface: `GenerateKeyPair`, `DeriveKeyPair`, `KeyPairFromSecretKey` (a 48-byte secret key read back into its key pair, BL-2812), `Blind`, `BlindEvaluate` (a batch, with one DLEQ
  proof), `VerifyProof`, `Finalize`, `ComputeOutput` (the unblind-and-hash half, for batch members) and `Evaluate`. Values are
  bytes: 49-byte compressed points, 48-byte scalars, a 96-byte proof. Overloads with an explicit blind or proof scalar replay vectors.
- A bad value from a peer comes back as a `VoprfStatus` inside a `VoprfResult<T>`, never an exception (invalid element, invalid
  scalar including zero, invalid input, invalid proof, proof not verified, key derivation failed).
- Internals: `P384Curve`/`P384Field`/`P384Point`/`P384JacobianMath` (the curve on `BigInteger`), `ExpandMessageXmd` and `P384HashToCurve`
  (RFC 9380 `P384_XMD:SHA-384_SSWU_RO_`), `DleqProof`, `VoprfContext` (context string and tags).
- Randomness comes in as an `IRandomByteSource` (`SystemRandomByteSource`, or `SeededRandomByteSource` in a test). No static mutable state.

References nothing (ProtocolIsolationTests row). Tested against RFC 9497 Appendix A.4 (P384-SHA384) and RFC 9380 Appendix J.2.1 and K,
copied from the RFC text. Not constant-time: `BigInteger` is not, so use it for tests and stand-in servers, not to protect a production key.
