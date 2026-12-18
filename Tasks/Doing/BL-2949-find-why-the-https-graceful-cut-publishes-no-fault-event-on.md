---
id: BL-2949
title: Find why the HTTPS graceful cut publishes no fault event on win-arm64
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsASurlCutDownloadTests.cs]
requirement: none
created: 2026-12-18
completed:
---
# BL-2949 — Find why the HTTPS graceful cut publishes no fault event on win-arm64

## Goal

The cause of the missing `FaultApplied` event on win-arm64 is found and fixed, and `DownloadOverHttps_CutAfterBytes_OnWindows_ExitsAsMeasured("graceful",18)` stops failing release runs.

## Context

Release run 50309319525 (tag v0.4.0-preview.28, commit d040a5782) failed its "Conformance against the published win-arm64" job (job 155191843164) on this test. That blocked the release until a rerun. BL-2517 (Done, 2026-12-10) added diagnostics and one retry on a fresh server; its Log says any later logged first-attempt miss is a new task. This is that miss, and both attempts missed.

What the log shows for both attempts:
- Upstream curl exited with 18 ("Transferred a partial file"), which is the measured, expected exit, and had exited.
- It kept 11,855 bytes.
- The server recorded 2 events, starting with ExchangeStartedEvent, but no FaultApplied, so `CutEvent` was null.

So curl saw the cut, yet the fault event was never published within the wait. Questions to answer:
- What is the second event?
- Did the cut happen through the fault rule, or did the connection end another way (a TLS close, the stream disposed early, a write error) before the rule ran?
- Is the event published after a path that throws on ARM64 Windows?
- Is the 1-minute wait looking at the right event stream?

Read UpstreamCurlMeetsASurlCutDownloadTests.cs (AssertCutExitsAsync), the fault-applying code for a byte-count cut in the HTTP server, and how FaultAppliedEvent is published. A Windows ARM64 runner is not available locally. Reason from the code, and add the second event's kind and the cut path to the diagnostics if they are not already logged. If you need a CI result, use dispatch-workflow.ps1 (release workflow on a branch, with conformance on win-arm64).

## Acceptance criteria

- [ ] The Log names the cause, with evidence: the code path and the full event list of a failing attempt.
- [ ] The fix is in code, either the server's event publication or the test's wait. It does not widen a timeout alone, and upstream curl's measured exit codes do not change.
- [ ] win-arm64 conformance passes in two release runs, a dry run or a real one, with run IDs in the Log.
- [ ] Clean whole-solution build with -warnaserror, and the fast suite is green.

## Notes

## Log

- 2026-12-18: Created.
- 2026-12-18: Backlog -> Doing.
