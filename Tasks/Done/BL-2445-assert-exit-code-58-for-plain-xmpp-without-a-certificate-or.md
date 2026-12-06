---
id: BL-2445
title: Assert exit code 58 for plain xmpp without a certificate or loosening
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Console.UnitTests, Documentation/Conformance/Extended/Xmpp.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2445 — Assert exit code 58 for plain xmpp without a certificate or loosening

## Goal

Xmpp:Surl-Tls-2's exit code 58 for plain `xmpp` is asserted by a test.

## Context

`Documentation/Conformance/Extended/Xmpp.md` row Xmpp:Surl-Tls-2 says plain `xmpp` without a certificate and without `--allow-plaintext-auth` or `--allow-anonymous` fails at start with `CertificateProblem` (58), and admits "no test asserts exit code 58 for plain `xmpp` itself". Add `CommandLineRunnerExtendedProtocolTests.RunAsync_XmppWithoutACertificateOrLoosening_ExitsWithTheMissingCertificateCode` in `Application/Surl.Console.UnitTests`, beside `RunAsync_XmppsSchemeWithoutACertificate_ExitsWithTheMissingCertificateCode`, and a companion showing `--allow-plaintext-auth` lets it start.

Found by the matrix-assertion audit of 2026-12-05; the row now names this gap instead of claiming it. Rules: add tests only and change no production code. If the new test fails, leave it out, change neither code nor row, and file a task naming the failure. Every expected value comes from the protocol's specification and the ADRs; a Curl-port live test is never proof (ADR-0083).

## Acceptance criteria

- [x] A test that `surl xmpp://` with no certificate and no loosening exits 58 exists, passes, and is cited in Xmpp:Surl-Tls-2, whose "no test asserts exit code 58" note is removed.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Plain xmpp exit 58 test (already present, now cited) and an --allow-plaintext-auth companion are asserted in Xmpp:Surl-Tls-2
