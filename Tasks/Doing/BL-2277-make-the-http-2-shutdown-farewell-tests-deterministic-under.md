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
completed:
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

- [ ] `Notes` states the cause: which of the server or the test allowed the other frame order.
- [ ] Both tests assert the same frame order as now, with no retry, no real-time wait and no `Thread.Sleep`.
- [ ] Each of the two tests passes 200 runs in a row.
- [ ] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
