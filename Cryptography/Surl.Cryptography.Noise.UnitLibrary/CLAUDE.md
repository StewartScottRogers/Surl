# Surl.Cryptography.Noise.UnitLibrary

Holds `Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s` as WireGuard uses it (ADR-0219; Noise Protocol Framework revision 34; WireGuard whitepaper sections 5.4.2 and 5.4.3), the handshake only:

- `NoiseIkPsk2Responder.ReadInitiation` reads the 108-byte handshake payload of message 1 (`unencrypted_ephemeral`, `encrypted_static`, `encrypted_timestamp`) and returns a `NoiseInitiationResult`; its `Respond(presharedKey)` writes the 48-byte payload of message 2 (`unencrypted_ephemeral`, `encrypted_nothing`) and yields the two `NoiseTransportKeys`.
- `NoiseIkPsk2Initiator` is the same handshake from the other side. It is public so a test needs no second implementation; `surl` itself never initiates.
- `Tai64N.Encode` writes the 12-byte timestamp.
- `INoiseRandom` is where ephemeral private keys come from (`CryptographicNoiseRandom` by default); a test passes a fixed one.

The wire framing around the payloads (message type, sender and receiver index, `mac1`, `mac2`) is the WireGuard server's, not this library's. Whether an initiator's static key is allowed, which preshared key it has and whether its timestamp is newer than the last are the caller's decisions, taken between `ReadInitiation` and `Respond`.

A wrong static key, a wrong preshared key, a tampered message, a short message and an all-zero Diffie-Hellman result each give a named `NoiseHandshakeStatus`, never an exception. A call made in the wrong order, or a key of the wrong length, is the caller's bug and throws.

The RFC 8439 AEAD (`NoiseAead`) is written here over `ChaCha20.ApplyKeyStream` and `Poly1305`, not shared with `Hpke` or `Tls13` (ADR-0219 decision 1).

References `Blake2s`, `ChaCha20`, `Curve25519` and `Poly1305`; no socket, file or clock.
