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
completed:
---
# BL-3139 — Add the remaining RFC 9180 KEMs, KDFs and AEAD to HPKE for ECH keys

## Goal

`Surl.Cryptography.Hpke` has every RFC 9180 base-mode KEM, KDF and sealing AEAD, and an ECH key file may use any of them.

## Context

Part of BL-3089; ADR-0240 decision 10. Missing: DHKEM over P-256, P-384, P-521 and X448; HKDF-SHA384 and HKDF-SHA512; AES-256-GCM. X448 is `Surl.Cryptography.Curve448`.

## Acceptance criteria

- [ ] Each added KEM, KDF and AEAD is tested against the RFC 9180 Appendix A vectors.
- [ ] An ECH key file using each of them loads and completes a handshake; ADR-0240 decision 2 gets an amendment saying so.
- [ ] `Measure-CodeQuality.ps1` reports no failing member for the libraries changed, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
