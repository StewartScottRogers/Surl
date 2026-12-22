---
id: BL-2676
title: Build HPKE base mode in Surl.Cryptography.Hpke (RFC 9180: DHKEM X25519, HKDF-SHA256, AES-128-GCM)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2675]
touches: [Cryptography/Surl.Cryptography.Hpke.UnitLibrary, Cryptography/Surl.Cryptography.Hpke.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2676 — Build HPKE base mode in Surl.Cryptography.Hpke (RFC 9180: DHKEM X25519, HKDF-SHA256, AES-128-GCM)

## Goal

`Cryptography/Surl.Cryptography.Hpke.UnitLibrary` implements RFC 9180 HPKE in base mode for the suite DHKEM(X25519, HKDF-SHA256), HKDF-SHA256 and AES-128-GCM. It covers the receiver's `SetupBaseR`, `Open` and `Export`, and the sender's side for tests.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 5 and 15 (OHTTP and ODoH both seal with HPKE). ADR-0215 (BL-2675) places it.

Base class library only:
- `HKDF` and `AesGcm` from `System.Security.Cryptography`;
- X25519 from the hand-built `Surl.Cryptography.Curve25519.UnitLibrary`.

Hand-built is the answer, never a package (root `CLAUDE.md`).

Oracle: specification. RFC 9180 Appendix A.1.1 (`DHKEM(X25519, HKDF-SHA256), HKDF-SHA256, AES-128-GCM`, Base Setup Information and its encryptions and exports) is the test vector, copied from the RFC.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Cryptography/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row (referencing `Surl.Cryptography.Curve25519.UnitLibrary`, `Surl.Cryptography.ChaCha20.UnitLibrary` and `Surl.Cryptography.Poly1305.UnitLibrary`).
- [x] RFC 9180 A.1.1's `shared_secret`, `key`, `base_nonce` and `exporter_secret` are reproduced from its `skEm`, `pkEm`, `skRm` and `info` (a test).
- [x] Each A.1.1 encryption (sequence numbers 0, 1, 2, 4, 255 and 256) opens to its plaintext, and a tampered tag is refused with a named result (tests).
- [x] Each A.1.1 export value is reproduced (a test).
- [x] RFC 9180 A.2.1 (`DHKEM(X25519, HKDF-SHA256), HKDF-SHA256, ChaCha20Poly1305`): its `shared_secret`, `key`, `base_nonce`, first encryption and an export are reproduced (tests), and the AEAD is chosen by its id (`0x0001` or `0x0003`).
- [x] The sequence number refuses to wrap (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decision 1 and 9: the library also builds ChaCha20-Poly1305 (the key configuration advertises both AEADs, as RFC 9458 Appendix A does) and references Surl.Cryptography.ChaCha20 and Poly1305 as well as Curve25519; RFC 9180 A.2.1's vector is added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Surl.Cryptography.Hpke: RFC 9180 base mode, DHKEM(X25519), HKDF-SHA256, AES-128-GCM and ChaCha20-Poly1305, A.1.1 and A.2.1 reproduced, 100% line and branch
