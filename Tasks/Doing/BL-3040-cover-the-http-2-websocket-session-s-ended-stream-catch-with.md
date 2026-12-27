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
completed:
---
# BL-3040 — Cover the HTTP/2 WebSocket session's ended-stream catch without a race

## Goal

The catch in `WebSocketHttp2Connection.RunSessionAsync` is covered by a fast test on every run.

## Context

Coverage gate run 52044065468 (BL-3035, `windows-latest`) and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` on Windows both left lines 161 to 163 of `Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WebSocketHttp2Connection.cs` uncovered (line 81.25%): the `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)` of `RunSessionAsync` and its note. The published report of 2026-12-27T01:59Z and run 52046799888 had them covered, so whether they run depends on timing. BL-2968 did the same for the HTTP/3 session (commit 740a290cc).

## Acceptance criteria

- [ ] A test in `Surl.Protocol.Ws.UnitTests` reaches the catch without depending on timing and asserts the note it writes.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` reports no failing member.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
