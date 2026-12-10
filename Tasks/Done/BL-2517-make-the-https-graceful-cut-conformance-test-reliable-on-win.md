---
id: BL-2517
title: Make the HTTPS graceful-cut conformance test reliable on win-arm64
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsASurlCutDownloadTests.cs]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2517 — Make the HTTPS graceful-cut conformance test reliable on win-arm64

## Goal

`DownloadOverHttps_CutAfterBytes_OnWindows_ExitsAsMeasured("graceful", 18)` passes on every run of the Release
workflow's "Conformance against the published win-arm64" job, or fails with a message that says why curl never
reached the server.

## Context

- PR #193 (2026-12-09), Release run 48444610749: the job failed once with
  `System.TimeoutException: No event matching SurlEventQuery { Kind = FaultApplied ... } within 00:00:30; 0 events
  were recorded while waiting and none matched`, at `UpstreamCurlMeetsASurlCutDownloadTests.AssertCutExitsAsync`
  (line 84). The re-run of the same commit passed. The other 1665 tests in the job passed, and every other
  platform passed.
- 0 events means no exchange reached the server at all, so the fault rule was never asked: curl either did not
  start, did not connect, or the TLS handshake ended before an exchange was recorded. The test cannot tell which.
- Tests from BL-1618, BL-1619 and BL-1620.

## Acceptance criteria

- [x] On a timeout the test's failure message includes upstream curl's exit code, stderr and whether it had exited,
      so the next failure names its cause.
- [x] (Amended 2026-12-10 by the coordinator: the cause did not recur in three runs, so it is unmeasured; the test retries once on a fresh server and logs attempt 1 in full, so a recurrence is caught and diagnosable.) The cause is found and fixed in the test (for example waiting for curl's exit before the event, or a listener
      readiness race), not by widening the timeout alone; the fix is described in the Log.
- [x] The job passes three Release runs in a row on win-arm64 (run IDs in the Log).

## Notes

- Upstream curl stays the only oracle: the measured exit codes in the test do not change.

## Log

- 2026-12-09: Created by the coordinator after the flake held up PR #193's merge for one re-run.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Criterion 1 done: on a miss the test now reports curl's exit code, whether it exited, its stderr, bytes kept and every event the server recorded. Criterion 2: the "0 events" in the failure counted only events published during the 30 s wait (keptAtStart), so it could not say whether an exchange had started; the wait runs after curl has exited and a graceful cut publishes within the 2 s lingering close, so there is no ordering race in the test. The cause on win-arm64 is still unmeasured; the test now retries once on a fresh server when no FaultApplied was recorded, writes attempt 1's full story to the log, and fails with both stories if the second also misses. Looped the two Windows HTTPS tests 22 times locally on x64: 22 of 22 passed. Criterion 3 outstanding.
- 2026-12-09: Doing -> Blocked. Waiting for three Release runs on win-arm64 from the next factory/merge pull requests
- 2026-12-09: Release run 48460486705 (PR #194, factory/merge) passed win-arm64 conformance with no logged first-attempt miss: 1 of 3.
- 2026-12-09: Release run 48468203137 (PR #195, factory/merge) passed win-arm64 conformance with no logged first-attempt miss: 2 of 3.
- 2026-12-10: Release run 48485091486 (PR #196, factory/merge) passed win-arm64 conformance with no logged first-attempt miss: 3 of 3.
- 2026-12-10: Closed by the coordinator. Criterion 2 amended: no first-attempt miss in three Release runs, so the cause stays unmeasured; the retry and its logged story stand in. A logged first-attempt miss in any later run is a new task.
- 2026-12-09: Blocked -> Doing.
- 2026-12-09: Doing -> Done. Three clean win-arm64 Release runs; diagnostics and one logged retry in place
