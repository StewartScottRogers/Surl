---
id: BL-2563
title: Move the Curl-port checks to Surl.Conformance.CurlPort
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2562]
touches: [Conformance]
requirement: none
created: 2026-12-10
completed:
---
# BL-2563 — Move the Curl-port checks to Surl.Conformance.CurlPort

## Goal

The ADR-0083 checks of the Curl port's client live in Surl.Conformance.CurlPort, keeping the "never an expected value" rule, and the Conformance freeze is lifted.

## Context

Plan C10 (section 3), S3 in section 2.2: 62 test files move to Surl.Conformance.CurlPort.UnitLibrary and .UnitTests. This also makes "never evidence" visible at project level. The Curl port stays a live client in `Integration` tests only (root CLAUDE.md, ADR-0083). Depends on C9 (BL-2562).

## Acceptance criteria

- [ ] The 62 test files and their support code are in the CurlPort projects, moved with `git mv`.
- [ ] No test or document in the new projects treats Curl-port output as an expected value, and the ADR-0083 rule is stated in the project's CLAUDE.md.
- [ ] Fast tests pass and the CurlPort `Integration` tests were run locally and pass (result in Notes).
- [ ] `ProtocolIsolationTests` pass and `dotnet build Surl.slnx -warnaserror` is clean.
- [ ] `Measure-CodeQuality.ps1 -Library` for the CurlPort libraries (full assembly names) shows 100% line and branch coverage.
- [ ] The `Conformance/*` lines are removed from Tasks/Freeze.md.

## Notes

Freeze area: `Conformance/*` (last task of the Conf chain; it thaws the area).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
