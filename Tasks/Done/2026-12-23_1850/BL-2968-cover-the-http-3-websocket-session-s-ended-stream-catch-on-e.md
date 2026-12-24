---
id: BL-2968
title: Cover the HTTP/3 WebSocket session's ended-stream catch on every run, not only when the reset wins the race
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2968 — Cover the HTTP/3 WebSocket session's ended-stream catch on every run, not only when the reset wins the race

## Goal

Every fast run covers the `catch (OperationCanceledException)` in `WebSocketHttp3ExtendedConnectHandler.RunSessionAsync`.

## Context

Measured during BL-2962: `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` reports 100% line coverage on some runs and 99.71% on others, with lines 167-169 of `WebSocketHttp3ExtendedConnectHandler.cs` uncovered. Which it is depends on timing in the HTTP/3 tests (`WsHttp3Tests`): the catch is reached only when the stream or connection ends while the session is still running.

## Acceptance criteria

- [x] A no-network test reaches that catch deterministically, and repeated measuring runs report 100% line and branch coverage for `Surl.Protocol.Ws.UnitLibrary`.

## Notes

- Test only: `StreamTokenCancelledDuringTheSession_IsNotedAndEndsItWithNoFinAndNoReset` gives the handler a token and exchange of its own, so cancelling it cannot race the connection's end.
- Measured: six coverage runs of Surl.Protocol.Ws.UnitTests alone each gave 100% line and branch with lines 166-169 hit; the new test run by itself hits them too.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. A no-network test reaches the HTTP/3 session's ended-stream catch on every run; Surl.Protocol.Ws measures 100%.
