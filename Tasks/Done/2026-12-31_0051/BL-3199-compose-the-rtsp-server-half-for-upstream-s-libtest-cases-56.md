---
id: BL-3199
title: Compose the RTSP server half for upstream's libtest cases 567-572, 577, 689 and 3100
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Protocols/Http/Surl.Protocol.Rtsp.UnitLibrary, Protocols/Http/Surl.Protocol.Rtsp.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3199 — Compose the RTSP server half for upstream's libtest cases 567-572, 577, 689 and 3100

## Goal

Upstream cases 567, 568, 569, 570, 572, 577, 689 and 3100 run instead of skipping server-half-not-composed:rtsp on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). ADR-0248 plays every libtest case where the libtests binary is pinned; these eight name the rtsp server half, which the suite does not compose.

## Acceptance criteria

- [x] A ci.yml run of factory/phase-1 shows none of the eight skipped server-half-not-composed:rtsp, and any that fails has a task.

## Notes

- Built 2026-12-30: `RtspUpstreamTestCaseServer` in `Surl.Protocol.Rtsp`, composed for `%RTSPPORT`; ADR-0080 amendment (2026-12-30). `touches` grew by the two RTSP projects. Rtsp library coverage 100% line and branch.
- The proof needs a linux `ci.yml` run; the eight cases cannot run on Windows (no libtests pin).
- 2026-12-31: CI run 52921290418 (commit `686ee12f`): all eight pass on linux-x64, none skips `server-half-not-composed:rtsp`. Case 571, not one of the eight, skips `servercmd-unsupported:rtp` (BL-3204).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Waiting for a ci.yml run of factory/phase-1 to show cases 567-570, 572, 577, 689 and 3100 no longer skip server-half-not-composed:rtsp; code landed, not yet dispatched (a CI run was already in progress)
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. The eight RTSP libtest cases run and pass on linux-x64 (CI run 52921290418)
