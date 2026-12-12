---
id: BL-2811
title: Build VOPRF on P-384 in Surl.Cryptography.Voprf (RFC 9497, RFC 9380)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2745]
touches: [Cryptography/Surl.Cryptography.Voprf.UnitLibrary, Cryptography/Surl.Cryptography.Voprf.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2811 — Build VOPRF on P-384 in Surl.Cryptography.Voprf (RFC 9497, RFC 9380)

## Goal

`Cryptography/Surl.Cryptography.Voprf.UnitLibrary` implements the VOPRF of RFC 9497 for P384-SHA384 (mode 0x01): key derivation, blind, blind evaluate with its DLEQ proof, finalize, evaluate, and proof verification.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. Designed by ADR-0224 (BL-2745), decisions 6 and 9. Oracle: specification (ADR-0210). ADR-0224 decision 9 and Alternatives: type 1 is not left out. The BCL's P-384 types give no point addition or scalar multiplication, so the curve (on `BigInteger`, constant-time where practical), RFC 9380's `P384_XMD:SHA-384_SSWU_RO_` hash to curve with `expand_message_xmd` and the DLEQ proof are hand-built in this library, which references nothing. ADR-0002's table already has its row (ADR-0224). The test vectors are RFC 9497 Appendix A.5 (P384-SHA384, VOPRF) and RFC 9380 Appendix J.3.1, copied from the RFCs. Randomness for the blind and the proof comes from an injected source.

## Acceptance criteria

- [ ] The project and its `.UnitTests` twin exist in `Cryptography/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row.
- [ ] RFC 9380's P384_XMD:SHA-384_SSWU_RO_ vectors and RFC 9497 A.5's VOPRF vectors are reproduced: key derivation, blinded element, evaluated element with proof, and output (tests).
- [ ] A proof that does not verify, an element not on the curve and a zero scalar are each refused with a named result (tests).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
