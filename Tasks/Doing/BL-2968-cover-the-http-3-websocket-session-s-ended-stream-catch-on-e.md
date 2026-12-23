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
completed:
---
# BL-2968 — Cover the HTTP/3 WebSocket session's ended-stream catch on every run, not only when the reset wins the race

## Goal

Every fast run covers the `catch (OperationCanceledException)` in `WebSocketHttp3ExtendedConnectHandler.RunSessionAsync`.

## Context

Measured during BL-2962: `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` reports 100% line coverage on some runs and 99.71% on others, with lines 167-169 of `WebSocketHttp3ExtendedConnectHandler.cs` uncovered. Which it is depends on timing in the HTTP/3 tests (`WsHttp3Tests`): the catch is reached only when the stream or connection ends while the session is still running.

## Acceptance criteria

- [ ] A no-network test reaches that catch deterministically, and repeated measuring runs report 100% line and branch coverage for `Surl.Protocol.Ws.UnitLibrary`.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
