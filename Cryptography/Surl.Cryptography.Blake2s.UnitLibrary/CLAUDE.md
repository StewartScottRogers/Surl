# Surl.Cryptography.Blake2s.UnitLibrary

Holds BLAKE2s (RFC 7693) and what WireGuard builds on it (ADR-0219; whitepaper section 5.4):

- `Blake2sHasher` is the incremental hash (1 to 32 byte output, optional key of up to 32 bytes);
  `Blake2s` is the one-shot form: `Hash256` (WireGuard's `HASH`), `Hash` and `Mac128` (`MAC`, keyed, 16 bytes).
- `HmacBlake2s.Compute` is RFC 2104 HMAC over BLAKE2s-256 (WireGuard's `HMAC`); it also backs the seeded random source.
- `WireGuardKdf.Kdf1`, `Kdf2` and `Kdf3` are the whitepaper's `KDFn`.

References nothing. Bytes in, bytes out: no socket, no file, no clock, no random source.

Tested against RFC 7693 Appendix B ("abc") and Appendix E (the self-test grand hash), copied from the RFC.
