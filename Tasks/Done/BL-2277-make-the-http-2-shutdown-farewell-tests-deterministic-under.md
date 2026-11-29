---
id: BL-2277
title: Make the HTTP/2 shutdown-farewell tests deterministic under load
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: none
created: 2026-11-29
completed: 2026-11-29
---
# BL-2277 — Make the HTTP/2 shutdown-farewell tests deterministic under load

## Goal

The two shutdown-farewell tests of the HTTP/2 connection server pass on every run, loaded machine or not.

## Context

On 2026-11-29, on Windows, in a `Measure-CodeQuality.ps1` run (the whole solution's tests with coverage collected), two tests of `Protocols/Http/Surl.Http2.UnitTests/Http2ConnectionServerTests.cs` failed:

- `ServeAsync_ShutdownWhileAHandlerWaits_LetsItWriteFarewellTrailersBeforeTheGoAway` (line 97: the second-to-last frame was not the trailers `HEADERS` frame of stream 1).
- `ServeAsync_ShutdownWhileAHandlerWaits_LetsItWriteAFarewellResetBeforeTheGoAway` (line 118: the second-to-last frame was not the `RST_STREAM` `CANCEL` of stream 1).

Both passed in the plain fast test run made just before it. A failure stops `Measure-CodeQuality.ps1` before it reports. The behaviour they pin is ADR-0116 amendment 1: the handler's farewell write comes before the connection's `GOAWAY` `NO_ERROR`. The cause was not investigated: find whether the server can write `GOAWAY` first (a library defect) or the test races the server.

## Acceptance criteria

- [x] `Notes` states the cause: which of the server or the test allowed the other frame order.
- [x] Both tests assert the same frame order as now, with no retry, no real-time wait and no `Thread.Sleep`.
- [x] Each of the two tests passes 200 runs in a row.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Cause: the server (a library defect), not the test. Cancelling the exchange cancels
  `connectionEnd`, whose callbacks run newest first: the stream's token is cancelled before
  `streamWrites`. A handler woken in that gap could write its farewell and return while
  `streamWrites` was still live, so `Http2ConnectionServer.ServeStreamAsync` then wrote
  `RST_STREAM` `NO_ERROR` (the client's half was still open) between the farewell and the
  `GOAWAY`. That frame was the second-to-last one both tests saw.
- Fix: after a handler returns, `ServeStreamAsync` skips that reset when the exchange's own token
  is cancelled; that token reads cancelled before any of its callbacks run. A limit refusal's
  reset (`TryWriteLimitRefusalAsync`) is unchanged.
- No ADR: this makes ADR-0116 amendment 1's frame order hold every time; it decides nothing new.
- New test `ServeAsync_HandlerDoneBeforeTheShutdownReachesTheStreamWrites_IsNotFollowedByRstStreamNoError`
  forces the gap (its handler finishes inside the cancellation callback). Before the fix it
  failed, and so did the farewell-reset test in the same run.
- 200 runs: one `dotnet test` run took about 21 s here and a 200-iteration shell loop hit the
  60-minute limit, so a temporary test method (removed afterwards) called both tests in turn
  500 times in each of 4 parallel loops, 2,000 runs of each with the fix; all passed.
- `dotnet format --verify-no-changes` clean; fast tests 31,536 passed, 3 skipped, 0 failed.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. HTTP/2 server writes only a handler's farewell before the shutdown GOAWAY; the two farewell tests are deterministic
