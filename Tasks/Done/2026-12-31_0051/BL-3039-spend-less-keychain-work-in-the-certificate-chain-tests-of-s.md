---
id: BL-3039
title: Spend less keychain work in the certificate chain tests of Surl.Networking.UnitTests
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3039 — Spend less keychain work in the certificate chain tests of Surl.Networking.UnitTests

## Goal

`Surl.Networking.UnitTests` alone takes 240 seconds or less on `macos-15-intel`, so that a slow runner stays under 5 minutes.

## Context

BL-3021 brought it from 12 minutes to 281 seconds, 19 under its limit (run 52038959462). The slowest tests left there, by that
run's results file, are chain and intermediate store tests: `CreateTls13Options_TrustAnchors_TrustsAChainThatEndsAtAnAnchorWithItsIntermediate`
(50 s), `CreateAuthenticationOptions_Intermediates_AreInTheCertificateContext` (45 s),
`Dispose_AnIntermediateTheUserHeldAlongsideALeasedOne_IsNeverRemoved` (45 s) and `IsChainTrusted_LeafWithoutItsIntermediate_IsFalse`
(40 s). They run side by side, so these times overlap. A test that watches the certificate store needs a chain of its own;
one that only reads a chain may be able to share it (`TestCertificates`, BL-3021).

## Acceptance criteria

- [x] The project alone takes 240 seconds or less on `macos-15-intel`, or the Notes show by measurement why it cannot without weakening a test. The run is named in the Notes.
- [x] The same 838 tests run, and no assertion is removed or weakened.
- [x] No two tests that change or watch the certificate store share a certificate.

## Notes

- Change: cherry-picked from commit 357f099db on `factory/bl-3039-work`.
  Test certificate authorities never get a private key attached; leaves that are only verified are public-only; off Windows a
  served or presented leaf skips the PKCS#12 round trip; `TemporaryTlsFiles.CreateCertificate` signs without
  `CreateSelfSigned`; five settings tests with no intermediates use the shared server certificate. No test, assertion or
  production code changed; tests that add to the certificate store keep their own certificates.
- Windows counts for one run of the project (temporary instrumentation, removed): certificates generated 164 -> 159,
  given a private key 178 -> 63, PKCS#12 imports 113 -> 89 (on a Mac fewer, by the skipped round trips). Tests 838
  before and after (832 passed, 6 skipped).
- Mac: run 52047091083 (temporary ci.yml on `factory/bl-3039-work` at cb5c18e25, never to be merged), job 160929161691 on
  `macos-15-intel`: the project alone took 154 s wall (test duration 2 m 29 s; limit 240, 281 before), 838 tests, 798 passed,
  40 skipped, 0 failed.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Built and green on Windows; measuring on macos-15-intel, run 52047091083.
- 2026-12-26: Doing -> Blocked. Waiting for run:52047091083 (ci.yml)
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Run 52047091083 passed: 154 s alone on macos-15-intel.
- 2026-12-26: Doing -> Done. Surl.Networking.UnitTests takes 154 s alone on macos-15-intel, 838 tests as before
