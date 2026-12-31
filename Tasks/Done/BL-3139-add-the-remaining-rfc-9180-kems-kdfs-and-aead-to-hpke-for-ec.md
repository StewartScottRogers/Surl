---
id: BL-3139
title: Add the remaining RFC 9180 KEMs, KDFs and AEAD to HPKE for ECH keys
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3104]
touches: [Cryptography/Surl.Cryptography.Hpke.UnitLibrary, Cryptography/Surl.Cryptography.Hpke.UnitTests, Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Cryptography/Surl.Tls13.UnitLibrary, Cryptography/Surl.Tls13.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3139 — Add the remaining RFC 9180 KEMs, KDFs and AEAD to HPKE for ECH keys

## Goal

`Surl.Cryptography.Hpke` has every RFC 9180 base-mode KEM, KDF and sealing AEAD, and an ECH key file may use any of them.

## Context

Part of BL-3089; ADR-0240 decision 10. Missing: DHKEM over P-256, P-384, P-521 and X448; HKDF-SHA384 and HKDF-SHA512; AES-256-GCM. X448 is `Surl.Cryptography.Curve448`.

## Acceptance criteria

- [x] Each added KEM, KDF and AEAD is tested against the RFC 9180 Appendix A vectors (Appendix A has none for P-384, X448 or HKDF-SHA384; see Notes).
- [x] An ECH key file using each of them loads and completes a handshake; ADR-0240 decision 2 gets an amendment saying so.
- [x] `Measure-CodeQuality.ps1` reports no failing member for the libraries changed, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- Appendix A covers P-256 (A.3 to A.5), P-521 with HKDF-SHA512 and AES-256-GCM (A.6) and HKDF-SHA512 with P-256 (A.4); the
  base-mode sections are replayed. It has no vector for DHKEM(P-384), DHKEM(X448) or HKDF-SHA384: those are tested with the
  published exchanges of RFC 5903 section 8.2 and RFC 7748 section 6.2 under a key schedule the test writes again from RFC 9180
  sections 4 and 5.1.
- The NIST public point of a private key is hand-built (`HpkeNistCurve`): not every platform imports a private key without it.
- ADR-0240 amendment 1 and ADR-0002's table; `ProtocolIsolationTests` (outside `touches`) gained the HPKE to Curve448 row.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. HPKE has every RFC 9180 base-mode KEM, KDF and AEAD, and an ECH key file may use any of them
