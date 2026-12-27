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
completed:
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

- [ ] The project alone takes 240 seconds or less on `macos-15-intel`, or the Notes show by measurement why it cannot without weakening a test. The run is named in the Notes.
- [ ] The same 838 tests run, and no assertion is removed or weakened.
- [ ] No two tests that change or watch the certificate store share a certificate.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
