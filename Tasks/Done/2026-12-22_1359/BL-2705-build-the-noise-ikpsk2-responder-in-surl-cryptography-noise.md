---
id: BL-2705
title: Build the Noise IKpsk2 responder in Surl.Cryptography.Noise
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2704]
touches: [Cryptography/Surl.Cryptography.Noise.UnitLibrary, Cryptography/Surl.Cryptography.Noise.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2705 — Build the Noise IKpsk2 responder in Surl.Cryptography.Noise

## Goal

`Cryptography/Surl.Cryptography.Noise.UnitLibrary` runs the responder side of `Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s` with WireGuard's prologue and construction. It reads the initiator's message, writes the response, and yields the two transport keys. It also has the initiator side for tests.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) places the library.

It builds on:
- `Surl.Cryptography.Blake2s` (BL-2704);
- `Surl.Cryptography.Curve25519` (X25519);
- `Surl.Cryptography.ChaCha20` and `Surl.Cryptography.Poly1305` (the AEAD of RFC 8439, hand-built, so it runs on every platform).

Ephemeral keys come from an injected random source.

Oracle: specification.
- The Noise Protocol Framework revision 34 (sections 5 (processing rules), 7.5 (IK) and 9 (psk modifiers)).
- The whitepaper section 5.4.2 and 5.4.3, for WireGuard's construction string `Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s`, identifier `WireGuard v1 zx2c4 Jason@zx2c4.com`, and `TAI64N` timestamp.

A handshake run by this library's own initiator and responder must agree. The test also checks each intermediate chaining key and hash against a computation spelled out from the whitepaper's equations.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Cryptography/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row.
- [x] A full handshake between the library's initiator and responder, with fixed keys and a fixed random source, yields equal transport keys on both sides, and the intermediate `Ci` and `Hi` match the whitepaper equations step by step (tests).
- [x] A wrong static key, a wrong preshared key and a tampered message each fail with a named result, never an exception out of the library (tests).
- [x] The response message's `encrypted_nothing` opens under the derived key (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: the AEAD is written inside Noise (not shared with Hpke or Tls13), and the initiator is public API; two criteria added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Noise IKpsk2 responder and initiator built; 100% line and branch coverage; whitepaper equations checked
