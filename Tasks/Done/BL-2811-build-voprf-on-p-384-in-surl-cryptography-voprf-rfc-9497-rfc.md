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
completed: 2026-12-12
---
# BL-2811 — Build VOPRF on P-384 in Surl.Cryptography.Voprf (RFC 9497, RFC 9380)

## Goal

`Cryptography/Surl.Cryptography.Voprf.UnitLibrary` implements the VOPRF of RFC 9497 for P384-SHA384 (mode 0x01): key derivation, blind, blind evaluate with its DLEQ proof, finalize, evaluate, and proof verification.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. Designed by ADR-0224 (BL-2745), decisions 6 and 9. Oracle: specification (ADR-0210). ADR-0224 decision 9 and Alternatives: type 1 is not left out. The BCL's P-384 types give no point addition or scalar multiplication, so the curve (on `BigInteger`, constant-time where practical), RFC 9380's `P384_XMD:SHA-384_SSWU_RO_` hash to curve with `expand_message_xmd` and the DLEQ proof are hand-built in this library, which references nothing. ADR-0002's table already has its row (ADR-0224). The test vectors are RFC 9497 Appendix A.5 (P384-SHA384, VOPRF) and RFC 9380 Appendix J.3.1, copied from the RFCs. Randomness for the blind and the proof comes from an injected source.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Cryptography/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row.
- [x] RFC 9380's P384_XMD:SHA-384_SSWU_RO_ vectors and RFC 9497 A.5's VOPRF vectors are reproduced: key derivation, blinded element, evaluated element with proof, and output (tests).
- [x] A proof that does not verify, an element not on the curve and a zero scalar are each refused with a named result (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

- The Context's section numbers were wrong: in the RFC text downloaded from rfc-editor.org on 2026-12-12, P384-SHA384 is RFC 9497 Appendix A.4 (A.5 is P521-SHA512) and `P384_XMD:SHA-384_SSWU_RO_` is RFC 9380 Appendix J.2.1 (J.3.1 is P-521). The tests replay A.4.2 (VOPRF, 3 vectors, one a batch of 2) and J.2.1 (5 vectors, P and Q0/Q1 and u), plus every expand_message_xmd vector of K.1 (SHA-256) and K.3 (SHA-512); RFC 9380 has no SHA-384 xmd vectors, so SHA-384 xmd is covered through J.2.1 and A.4.2.
- OPRF (0x00) and POPRF (0x02) modes are not built here (the task asks for VOPRF); the OPRF mode needs only another context string.
- Not constant-time (`BigInteger`), as the library's `CLAUDE.md` says.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. VOPRF P384-SHA384 built and RFC 9497 A.4.2 / RFC 9380 J.2.1 vectors replayed; 100% line and branch
