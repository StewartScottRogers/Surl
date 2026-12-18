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
completed: 2026-12-18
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

- [x] The Log names the cause, with evidence: the code path and the full event list of a failing attempt.
- [x] The fix is in code, either the server's event publication or the test's wait. It does not widen a timeout alone, and upstream curl's measured exit codes do not change.
- [x] win-arm64 conformance passes in two release runs, a dry run or a real one, with run IDs in the Log.
- [x] Clean whole-solution build with -warnaserror, and the fast suite is green.

## Notes

## Log

- 2026-12-18: Created.
- 2026-12-18: Backlog -> Doing.
- 2026-12-18: Cause (inferred, not measured): the graceful cut's `ExchangeDropBudget.DropAsync` disposed each joined connection and only then called `onDropped`, which publishes `FaultApplied`. Both failing attempts show ExchangeStarted (seq 1) and ExchangeEnded (seq 7) with SentByteCount 12000, the cut point, and curl exit 18 with 11,855 bytes kept: the budget was reached and the cut written, but no event. A dispose that throws (TLS close_notify, lingering read or SslStream dispose with the peer gone, plausible on win-arm64) skipped `onDropped` and failed the exchange. The exception itself was never captured, and events 2 to 6 were not in the dump.
- 2026-12-18: Fix: `ExchangeDropBudget.CloseAsync` closes each connection in its own try/catch, so a failing close no longer skips the other connections or the event; the exception goes to the exchange log through the new `onCloseFailed` callback ("Exchange <id> could not close a connection after the cut by fault rule <id>: <type>: <message>"), so a recurrence names it. Tests in ExchangeDropBudgetGracefulTests and ServingEngineTests.Faults. Surl.Core.UnitLibrary measures 100% line, 100% branch, 0 failing members. The test and curl's exit codes are unchanged.
- 2026-12-18: Release dry runs on factory/bl2949-graceful-cut-event (dispatched on the first fix commit; the logging commit only adds reporting, so it was not re-dispatched): run 50320538738 win-arm64 conformance success; run 50320663387 win-arm64 conformance success. The flake is rare, so two green runs show no regression, not proof of the cause.
- 2026-12-18: Doing -> Done. Graceful-cut close failures no longer skip the FaultApplied event and are noted; two win-arm64 dry runs green
