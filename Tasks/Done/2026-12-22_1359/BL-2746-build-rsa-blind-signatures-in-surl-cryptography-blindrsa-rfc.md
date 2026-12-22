---
id: BL-2746
title: Build RSA blind signatures in Surl.Cryptography.BlindRsa (RFC 9474)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2745]
touches: [Cryptography/Surl.Cryptography.BlindRsa.UnitLibrary, Cryptography/Surl.Cryptography.BlindRsa.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2746 — Build RSA blind signatures in Surl.Cryptography.BlindRsa (RFC 9474)

## Goal

`Cryptography/Surl.Cryptography.BlindRsa.UnitLibrary` implements RSABSSA-SHA384-PSS-Deterministic (and the other RFC 9474 variants if they cost no more than a parameter):
- the client side, for tests: `Prepare`, `Blind`, `Finalize`;
- the server side: `BlindSign`;
- `Verify`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. ADR-0224 (BL-2745) places the library.

The BCL's `RSA` has no raw RSA operation on a blinded message. Do it with `System.Numerics.BigInteger.ModPow` on `RSAParameters`, with the CRT form, and check the result as RFC 9474 section 4.3 requires. EMSA-PSS encoding uses the BCL's SHA-384. The randomness for blinding and salt comes from an injected source.

Oracle: specification, RFC 9474 sections 4 and 5, and its Appendix A test vectors.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Cryptography/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row.
- [x] RFC 9474 Appendix A's RSABSSA-SHA384-PSS-Deterministic vector is reproduced: the prepared message, the blinded message from the vector's blinding inverse and salt, the blind signature, and the final signature (tests).
- [x] `Verify` accepts the vector's signature and refuses a changed message or signature (tests).
- [x] A blind signature that fails the RSA check (a fault in the CRT path) is refused rather than returned, as section 4.3 requires (a test).
- [x] Seeded key generation: the same seed bytes give the same 2048-bit key (65537 exponent, passes a verify of a signature it makes), and a different seed a different key (tests; the generation tests are few and marked slow).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0224 (BL-2745): also builds seeded 2048-bit RSA key generation (a Miller-Rabin prime search over a caller-supplied byte stream) for `--privacy-pass-seed`; type 2 uses salt length 48, modulus 2048, and the library references nothing. Criterion added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Built `Surl.Cryptography.BlindRsa` (all four RFC 9474 variants, CRT BlindSign with the section 4.3 check, EMSA-PSS and MGF1 over SHA384, seeded key generation). RFC 9474 Appendix A.1 to A.4 reproduced from the RFC text (rfc-editor.org, read 2026-12-11; note the vectors use a 4096-bit key, not 2048). Measured 100% line, 100% branch, 0 failing members (Measure-CodeQuality.ps1 -Library Surl.Cryptography.BlindRsa.UnitLibrary).
- 2026-12-11: Doing -> Done. RFC 9474 blind RSA built in Surl.Cryptography.BlindRsa; Appendix A.1-A.4 reproduced; 100% line and branch measured
