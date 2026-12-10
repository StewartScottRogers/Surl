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
completed:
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

- [ ] On a timeout the test's failure message includes upstream curl's exit code, stderr and whether it had exited,
      so the next failure names its cause.
- [ ] The cause is found and fixed in the test (for example waiting for curl's exit before the event, or a listener
      readiness race), not by widening the timeout alone; the fix is described in the Log.
- [ ] The job passes three Release runs in a row on win-arm64 (run IDs in the Log).

## Notes

- Upstream curl stays the only oracle: the measured exit codes in the test do not change.

## Log

- 2026-12-09: Created by the coordinator after the flake held up PR #193's merge for one re-run.
- 2026-12-09: Backlog -> Doing.
