---
id: BL-3021
title: Spend less macOS keychain work in Surl.Networking.UnitTests
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3015]
touches: [Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3021 — Spend less macOS keychain work in Surl.Networking.UnitTests

## Goal

`Surl.Networking.UnitTests` runs alone on `macos-15-intel` in 5 minutes or less, with every test it has today.

## Context

BL-3015 measured 12 minutes alone there (run 51906559773, job `Measure alone`): `securityd` does the keychain work behind each test certificate (`SecKeychainCreate`, `SecKeychainItemImport`, `SecTrustEvaluate`), and each certificate is made anew by `TestCertificates`. Sharing certificates between tests that do not need their own is the first thing to try. Under a heavy load `DisposeAsync_TheUnfinishedSecuredReadFailsOnAMalformedRecord_StillDiscardsUnderTls` failed once after 1 m 11 s (job 159896562269).

## Acceptance criteria

- [x] A run on `macos-15-intel` of the project alone takes 5 minutes or less, named in the Notes.
- [x] The test total is the same as before; none is skipped, moved to `Integration` or given a weaker assertion.

## Notes

- Mac: run 52038959462 (`CI` on `factory/bl-3021-work` at 7bb6f62d0, a temporary ci.yml holding only a measuring job, never to
  be merged), job 160902947304 on `macos-15-intel`: the project alone took 281 s wall (test duration 4 m 38 s), 838 tests,
  798 passed, 40 skipped, 0 failed. BL-3015 measured 12 m 2 s (run 51906559773) with the same totals.
- Windows counts for one run of the project (temporary instrumentation, removed): certificates generated 284 -> 164,
  imported 249 -> 160. Tests 838 before and after (832 passed, 6 skipped).
- Shared: one server certificate, its servable re-import and one `ServerTlsSettings` (`TestCertificates.Shared*`), each a
  `Lazy<T>`, immutable after first use. No test declares them with `using`, disposes or changes them; a test that sets
  `AcceptedVersions`, trusts an authority, uses an intermediate or disposes builds its own settings. Certificate file,
  import, trust, store, throwaway and verifier tests keep their own certificates.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. 281 s alone on macos-15-intel (run 52038959462), 838 tests as before
