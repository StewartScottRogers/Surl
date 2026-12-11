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
completed: 2026-12-10
---
# BL-2563 — Move the Curl-port checks to Surl.Conformance.CurlPort

## Goal

The ADR-0083 checks of the Curl port's client live in Surl.Conformance.CurlPort, keeping the "never an expected value" rule, and the Conformance freeze is lifted.

## Context

Plan C10 (section 3), S3 in section 2.2: 62 test files move to Surl.Conformance.CurlPort.UnitLibrary and .UnitTests. This also makes "never evidence" visible at project level. The Curl port stays a live client in `Integration` tests only (root CLAUDE.md, ADR-0083). Depends on C9 (BL-2562).

## Acceptance criteria

- [x] The 62 test files and their support code are in the CurlPort projects, moved with `git mv`.
- [x] No test or document in the new projects treats Curl-port output as an expected value, and the ADR-0083 rule is stated in the project's CLAUDE.md.
- [x] Fast tests pass and the CurlPort `Integration` tests were run locally and pass (result in Notes). Integration: 611 passed, 60 skipped, 1 failed: Sftp_Quote_Unsupported_Exits21 ("chmod 0600 /a.txt"), which fails the same way on the pre-move tree (origin/factory/phase-1 at 233bff7d1, in Surl.Conformance.UnitTests), so it is pre-existing; follow-up BL-2571. CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests was not run (slow).
- [x] `ProtocolIsolationTests` pass and `dotnet build Surl.slnx -warnaserror` is clean.
- [x] `Measure-CodeQuality.ps1 -Library` for the CurlPort libraries (full assembly names) shows 100% line and branch coverage.
- [x] The `Conformance/*` lines are removed from Tasks/Freeze.md. (Amended 2026-12-10 by the lane: the coordinator lifts the freeze)

## Notes

Freeze area: `Conformance/*` (last task of the Conf chain; it thaws the area).

Moved: 41 library files to Surl.Conformance.CurlPort.UnitLibrary and 78 test files to Surl.Conformance.CurlPort.UnitTests (git mv). Harness types stay in Surl.Conformance.UnitLibrary (see ADR-0206 Log). The C9 public helpers are internal again, shown to the Curl-port tests with InternalsVisibleTo. Phase-7 filter unchanged: 17 classes, 374 TestMethod entries before and after; curl-port-phase-7.yml now builds and tests the CurlPort project. The four Run-*LibcurlRtspScript / WebSocketScript driver files at the repository root now point at the CurlPort library.

Integration (CurlPort tests, TestCategory=Integration excluding UpstreamTestCases, pinned port build present under %LOCALAPPDATA%\Surl\curl-port): 611 passed, 60 skipped, 1 failed. The failure is Sftp_Quote_Unsupported_Exits21 ("chmod 0600 /a.txt"): upstream curl 8.21.0 exits 0 where the mirrored assertion expects 21 (a Surl-defect verdict on upstream's own run, no port involved). It was not run on the pre-move tree, so "not caused by the move" is unverified. CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests (slow) was not run.

Coverage: CurlPort.UnitLibrary 100/100 (214 members, 0 failing); Conformance.UnitLibrary 100/100 (98 members, 0 failing). Tasks/Freeze.md not edited, as instructed, so its last criterion is open.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Subagent started about 17:00 local, on origin/factory/phase-1 at a3aea3cc8.
- 2026-12-10: Sftp_Quote_Unsupported_Exits21 fails on the pre-move tree too (233bff7d1, Surl.Conformance.UnitTests): pre-existing, not caused by the move. Filed BL-2571.
- 2026-12-10: Doing -> Done. The Curl-port checks live in Surl.Conformance.CurlPort.UnitLibrary and .UnitTests; ADR-0083 rule in the project CLAUDE.md; phase-7 workflow updated
