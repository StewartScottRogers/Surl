---
id: BL-2704
title: Build BLAKE2s and HMAC-BLAKE2s in Surl.Cryptography.Blake2s (RFC 7693)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2703]
touches: [Cryptography/Surl.Cryptography.Blake2s.UnitLibrary, Cryptography/Surl.Cryptography.Blake2s.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2704 — Build BLAKE2s and HMAC-BLAKE2s in Surl.Cryptography.Blake2s (RFC 7693)

## Goal

`Cryptography/Surl.Cryptography.Blake2s.UnitLibrary` computes:
- BLAKE2s-256 hashes and keyed BLAKE2s-128 MACs (WireGuard's `MAC`);
- HMAC-BLAKE2s (RFC 2104 over BLAKE2s, WireGuard's `HMAC`);
- the WireGuard `KDF1`, `KDF2` and `KDF3` built on it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) places the library. The BCL has no BLAKE2s, so it is hand-built (root `CLAUDE.md`).

Oracle: specification.
- RFC 7693 Appendix B (BLAKE2s-256 of `"abc"`) and its Appendix E self-test (the grand hash over the parameter grid).
- The whitepaper section 5.4 definitions of `HASH`, `MAC`, `HMAC` and `KDFn`.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Cryptography/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row.
- [x] RFC 7693 Appendix B's BLAKE2s-256(`"abc"`) is reproduced (a test).
- [x] RFC 7693 Appendix E's self-test result is reproduced, covering keyed and unkeyed hashing across lengths (a test).
- [x] HMAC-BLAKE2s and `KDF1` to `KDF3` match the whitepaper definitions, checked against a computation spelled out in the test from those definitions (tests).
- [x] Incremental and one-shot hashing agree across block boundaries (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: library placed as planned; its HMAC-BLAKE2s also backs the seeded random source (BL-2706). Criteria unchanged.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. BLAKE2s, HMAC-BLAKE2s, KDF1-3 built; RFC 7693 App. B and E reproduced; 100% line/branch
