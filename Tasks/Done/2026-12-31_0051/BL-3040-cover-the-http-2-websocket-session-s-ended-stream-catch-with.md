---
id: BL-3040
title: Cover the HTTP/2 WebSocket session's ended-stream catch without a race
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: NFR-002
created: 2026-12-26
completed: 2026-12-26
---
# BL-3040 — Cover the HTTP/2 WebSocket session's ended-stream catch without a race

## Goal

The catch in `WebSocketHttp2Connection.RunSessionAsync` is covered by a fast test on every run.

## Context

Coverage gate run 52044065468 (BL-3035, `windows-latest`) and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` on Windows both left lines 161 to 163 of `Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WebSocketHttp2Connection.cs` uncovered (line 81.25%): the `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)` of `RunSessionAsync` and its note. The published report of 2026-12-27T01:59Z and run 52046799888 had them covered, so whether they run depends on timing. BL-2968 did the same for the HTTP/3 session (commit 740a290cc).

## Acceptance criteria

- [x] A test in `Surl.Protocol.Ws.UnitTests` reaches the catch without depending on timing and asserts the note it writes.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` reports no failing member.

## Notes

- Test only, no production change: `StreamTokenCancelledDuringTheSession_IsNotedAndEndsItWithNoEndStreamAndNoResetCancel` in `WsHttp2Tests` gives the session a token of its own and cancels it with `Cancel()` as soon as the handler first waits, on the server read loop's own thread, so no client reset or end of connection can come first.
- The handler may send no `RST_STREAM` `CANCEL`; whether the server then sends `NO_ERROR` for the unended request depends on when the connection reads its end, so the test does not assert it.
- Measured: 50 runs of the new test in a row passed; `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` reported 0 failing members 3 times of 3.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Test added; 50 repeats and 3 coverage runs clean.
- 2026-12-26: Doing -> Done. The HTTP/2 session's ended-stream catch is covered without a race
