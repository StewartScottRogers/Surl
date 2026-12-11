---
id: BL-2747
title: Read and write the Privacy Pass token encodings in Surl.PrivacyPass (RFC 9577, RFC 9578)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2746]
touches: [Protocols/Http/Surl.PrivacyPass.UnitLibrary, Protocols/Http/Surl.PrivacyPass.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2747 — Read and write the Privacy Pass token encodings in Surl.PrivacyPass (RFC 9577, RFC 9578)

## Goal

`Protocols/Http/Surl.PrivacyPass.UnitLibrary` reads and writes the following:
- `TokenChallenge`, and the `WWW-Authenticate: PrivateToken` and `Authorization: PrivateToken` field values (base64url);
- type 2 `TokenRequest` and `TokenResponse`, and `Token`;
- the issuer directory JSON and the token key encoding with its key ID (SHA-256 of the encoded key).

It also has the checks an origin runs on a `Token`: type, nonce, challenge digest, key ID and signature (by `Surl.Cryptography.BlindRsa`).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. ADR-0224 (BL-2745) places the library and its ADR-0002 row. BL-2746 built Blind RSA. JSON is written with `System.Text.Json`'s writer, AOT-safe.

Oracle: specification (ADR-0210):
- RFC 9577 sections 2.1 and 2.2 (challenge and redemption) and its `TokenChallenge` structure;
- RFC 9578 sections 4 (issuer directory) and 6 (type 2: `TokenRequest` with `token_type` 0x0002, `truncated_token_key_id`, `blinded_msg`; `TokenResponse` `blind_sig`; `Token` layout; the public key encoding).

Test values are written from those sections. Where an RFC gives a test vector for an encoding, it is used.

## Acceptance criteria

- [ ] The project and its `.UnitTests` twin exist in `Protocols/Http/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row.
- [ ] Each structure round-trips, and its bytes match a hand-written layout from the RFC (tests).
- [ ] A full issuance done in the test (prepare, blind, issuer signs, finalize) yields a `Token` the origin check accepts (a test).
- [ ] A token for another challenge, another key, a wrong type, or a bad signature is each refused with a named reason (tests).
- [ ] The `WWW-Authenticate` value for a challenge and key matches RFC 9577's grammar byte for byte (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
