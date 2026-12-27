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
completed:
---
# BL-3021 — Spend less macOS keychain work in Surl.Networking.UnitTests

## Goal

`Surl.Networking.UnitTests` runs alone on `macos-15-intel` in 5 minutes or less, with every test it has today.

## Context

BL-3015 measured 12 minutes alone there (run 51906559773, job `Measure alone`): `securityd` does the keychain work behind each test certificate (`SecKeychainCreate`, `SecKeychainItemImport`, `SecTrustEvaluate`), and each certificate is made anew by `TestCertificates`. Sharing certificates between tests that do not need their own is the first thing to try. Under a heavy load `DisposeAsync_TheUnfinishedSecuredReadFailsOnAMalformedRecord_StillDiscardsUnderTls` failed once after 1 m 11 s (job 159896562269).

## Acceptance criteria

- [ ] A run on `macos-15-intel` of the project alone takes 5 minutes or less, named in the Notes.
- [ ] The test total is the same as before; none is skipped, moved to `Integration` or given a weaker assertion.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
