---
id: BL-2442
title: Test S3 served under TLS-SRP without a certificate
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.UnitTests, Application/Surl.Console.UnitTests, Documentation/Conformance/Extended/S3.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2442 — Test S3 served under TLS-SRP without a certificate

## Goal

S3:Surl-Tls-1's TLS-SRP clause is proved by a test.

## Context

`Documentation/Conformance/Extended/S3.md` row S3:Surl-Tls-1 says `s3` is secured by `--cert`, `--self-signed` or TLS-SRP (`--tlsauthtype SRP` or `--tlsuser`), exiting 58 with none of the three (ADR-0122 Amendment 5), and now admits "no S3 test covers TLS-SRP". Add tests that an `s3` listen URL under TLS-SRP needs no certificate: the composition decision (as `ServerTlsCompositionTests.FindListenUrlWithoutCertificate_XmppUnderTlsSrp_IsNull` does for Xmpp, in `Application/Surl.Composition.UnitTests`) and, if the existing harness allows it without production change, that `surl` with `s3://` and `--tlsauthtype SRP --tlsuser` starts instead of exiting 58 (`Application/Surl.Console.UnitTests/CommandLineRunnerExtendedProtocolTests.cs`).

Found by the matrix-assertion audit of 2026-12-05; the row now names this gap instead of claiming it. Rules: add tests only and change no production code. If the new test fails, leave it out, change neither code nor row, and file a task naming the failure. Every expected value comes from the protocol's specification and the ADRs; a Curl-port live test is never proof (ADR-0083).

## Acceptance criteria

- [x] Tests that `s3` under TLS-SRP needs no certificate exist, pass, and are cited in S3:Surl-Tls-1, whose "no S3 test covers TLS-SRP" note is removed.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. S3 under TLS-SRP tests added (composition and console), row S3:Surl-Tls-1 cites them; 32456 fast tests passed
