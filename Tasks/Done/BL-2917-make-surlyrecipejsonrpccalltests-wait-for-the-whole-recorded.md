---
id: BL-2917
title: Make SurlyRecipeJsonRpcCallTests wait for the whole recorded request before asserting its body
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2917 — Make SurlyRecipeJsonRpcCallTests wait for the whole recorded request before asserting its body

## Goal

`SurlyRecipeJsonRpcCallTests.TheRecordedExchange_ShowsThePostTheRecipeSentAndTheBodyAnswered` passes every run on every platform.

## Context

In CI run 50023727549 (2026-12-17, `attempts=3`, commit `b963bd1b5`), the test (`Application/Surl.Api.UnitTests`, around line 63) failed in "Build and test (ubuntu-latest, attempt 1)" and passed in attempts 2 and 3. The recorded request bytes did not end with the posted JSON body. That points to the test reading the exchange event before the whole request was captured, or to the event being published before the body is read. Find which. If the server publishes an exchange before it has the whole request, that is a production defect a stand-in user would also hit: fix it there, not in the test. The test results artifact `test-results-ubuntu-latest-attempt-1` of that run has the trx.

## Acceptance criteria

- [x] The Log names the cause: test ordering, or the exchange event published before the whole request is read.
- [x] The fix is in the code at fault, with no added sleep or retry, and the time-dependent part uses the injected `TimeProvider`.
- [x] The test passes 50 consecutive local runs (`dotnet test --filter` on it in a loop) and the fast suite is green.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Cause: neither of the two guesses. The failing assertion was the Sent one (line 63): the recorded sent bytes held the response head and not yet the body. RecordingConnection.WriteAsync (and RecordingDatagramFlow.SendAsync) reported bytes to the exchange log, so to the event stream, AFTER the transport write returned, so a client could read the body and the test read the record before the event existed. Fix in Surl.Core: report first, then write. Test: RecordingConnectionTests.WriteAsync_ReportsTheBytesBeforeThePeerCanReadThem. 50 of 50 local runs of SurlyRecipeJsonRpcCallTests passed; Surl.Core coverage gate 0 failing members; fast suite green.
- 2026-12-17: Doing -> Done. Sent bytes are now reported before the transport write, so a recorded exchange never lacks bytes a client has read
