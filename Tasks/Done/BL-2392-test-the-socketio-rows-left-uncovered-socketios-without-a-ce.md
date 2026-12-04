---
id: BL-2392
title: Test the SocketIo rows left uncovered: socketios without a certificate, plaintext password refusal, no subprotocol on the upgrade
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: []
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2392 — Test the SocketIo rows left uncovered: socketios without a certificate, plaintext password refusal, no subprotocol on the upgrade

## Goal

Each SocketIo matrix row that BL-2384 found without a covering test has one, and its Covered by cell names it.

## Context

Rows in `Documentation/Conformance/Extended/SocketIo.md` marked UNCOVERED (BL-2384, 2026-12-04): SocketIo:Surl-0-1 (`socketios` without `--cert`, `--self-signed` or TLS-SRP fails with `CertificateProblem` 58; other extended schemes have a `RunAsync_<Scheme>WithoutACertificate_ExitsWithCertificateProblem` test in `Surl.Console.UnitTests/CommandLineRunnerExtendedProtocolTests.cs`, `socketios` has none), SocketIo:Surl-4-4 (plain `socketio` refuses a password without `--allow-plaintext-auth`; `socketios` logs in by default), and the no-`Sec-WebSocket-Protocol` half of SocketIo:RFC6455-4.2-1 (assert it in `SocketIoRequestAnswererTests`).

## Acceptance criteria

- [x] A test runs `socketios` without a certificate and expects exit code CertificateProblem (58).
- [x] A test shows plain `socketio` refusing a password without `--allow-plaintext-auth`, and `socketios` accepting it.
- [x] A test shows the 101 upgrade response carries no `Sec-WebSocket-Protocol` field.
- [x] The three UNCOVERED marks in the SocketIo matrix name those tests.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Tests added for socketios without a certificate, plaintext password refusal and the 101 without Sec-WebSocket-Protocol; matrix rows name them.
