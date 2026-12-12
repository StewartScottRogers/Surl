# Surl.Cryptography.Hpke.UnitLibrary

Holds hybrid public key encryption in base mode (RFC 9180), for Oblivious HTTP (RFC 9458) and
later Oblivious DNS over HTTPS (ADR-0215). One KEM and KDF: DHKEM(X25519, HKDF-SHA256) and
HKDF-SHA256; the AEAD is AES-128-GCM (`HpkeAead.Aes128Gcm`, id 0x0001) or ChaCha20-Poly1305
(`HpkeAead.ChaCha20Poly1305`, id 0x0003).

`Hpke.SetupBaseR` is the receiver (a gateway), `Hpke.SetupBaseS` the sender, which takes its
ephemeral private key from the caller so a test is deterministic. Both return an `HpkeContext`
with `Seal`, `TryOpen` and `Export`. A context refuses to use a sequence number at or past
2^96 - 1 (`InvalidOperationException`); a failed `TryOpen` does not advance the sequence.

`HpkeAeadCipher` is public (BL-2678): Oblivious HTTP seals its response under a key and nonce it derives itself (RFC 9458 section 4.4).

`HpkeBaseMode.ComputePublicKey` derives the public key of a private key (BL-2731; RFC 7748 section 6.1 vectors).

References the hand-built Curve25519, ChaCha20 and Poly1305 libraries only; HKDF and AES-GCM
are the base class library's. Bytes in, bytes out: no socket, no file, no clock, no random
source of its own.

Tested against RFC 9180 Appendix A.1.1 and A.2.1, copied from the RFC.
