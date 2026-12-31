# Surl.Cryptography.Hpke.UnitLibrary

Holds hybrid public key encryption in base mode (RFC 9180), for Encrypted Client Hello (ADR-0240),
Oblivious HTTP (RFC 9458) and Oblivious DNS over HTTPS (ADR-0215). Every base-mode KEM, KDF and
sealing AEAD of the RFC: DHKEM over P-256, P-384, P-521, X25519 and X448 (`HpkeKem`); HKDF-SHA256,
SHA384 and SHA512 (`HpkeKdf`); AES-128-GCM, AES-256-GCM and ChaCha20-Poly1305 (`HpkeAead`). Not
here: the PSK and Auth modes, the export-only AEAD and `DeriveKeyPair`.

`HpkeBaseMode.SetupBaseR` is the receiver (a gateway), `SetupBaseS` the sender, which takes its
ephemeral private key from the caller so a test is deterministic. Both return an `HpkeContext`
with `Seal`, `TryOpen` and `Export`. The overloads that name no KEM or KDF use X25519 and
HKDF-SHA256. A context refuses to use a sequence number at or past 2^96 - 1
(`InvalidOperationException`); a failed `TryOpen` does not advance the sequence.

`HpkeKeyPair` is a receiver's private key with its public key, derived once; `HpkeSuite` names a
ciphersuite, and `HpkeSuite.CanSealWith` says whether a kdf_id and aead_id are implemented.

`HpkeAeadCipher` is public (BL-2678): Oblivious HTTP seals its response under a key and nonce it derives itself (RFC 9458 section 4.4).

`HpkeBaseMode.ComputePublicKey` derives the X25519 public key of a private key (BL-2731; RFC 7748 section 6.1 vectors).

X25519 and X448 are the hand-built Curve25519 and Curve448 libraries, ChaCha20-Poly1305 the
hand-built ChaCha20 and Poly1305; HKDF, AES-GCM and NIST ECDH are the base class library's. The
NIST public point of a private scalar is hand-built here (`HpkeNistCurve`), because not every
platform imports a private key without it. It is `BigInteger` double-and-add and **not
constant-time**: acceptable for a test server, and it runs once per key pair, never per handshake
with a kept key. Bytes in, bytes out: no socket, no file, no clock, no random source of its own.

Tested against RFC 9180 Appendix A.1.1 to A.6.1 (A.3.1 to A.6.1 copied verbatim into
`Fixtures/rfc9180-appendix-a-nist.txt`). The appendix has no vector for P-384, X448 or
HKDF-SHA384: those are tested with the exchanges of RFC 5903 section 8.2 and RFC 7748 section
6.2, under a key schedule the test writes again from RFC 9180 sections 4 and 5.1.
