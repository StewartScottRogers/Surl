---
id: BL-3004
title: Cover the two untested lines of the WebSocket STOMP session
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3004 — Cover the two untested lines of the WebSocket STOMP session

## Goal

`Surl.WebSocketSubprotocol.Stomp.UnitLibrary` meets the 100% line coverage gate again.

## Context

Measured by BL-3000 on 2026-12-24: 100% branch coverage, but two lines of `StompSession.cs`, which BL-3000 did not change, are run by no test.

## Acceptance criteria

- [x] Each of the two lines is covered by a test of the behaviour it gives, or removed because nothing can reach it.
- [x] The library has 100% line and branch coverage, measured before this box is ticked.

## Notes

- The two lines are `StompSession.cs` 332-333: the return in `SendAutoDeliveryAsync` when the send answers
  `NotTakenWhole` (a close was decided first, such as the client's `CLOSE`). Reachable, so kept and tested:
  `StompBusFilesTests.AutoDelivery_NotTakenWholeBecauseACloseWasDecided_StaysOnTheQueueAndIsNotPublishedAsSent`.
  With that return disabled the test fails. `Surl.Protocol.Ws.UnitTests` ran it end to end; the library's own tests did not.
- Coverage measured by `Surl.WebSocketSubprotocol.Stomp.UnitTests` alone (161 tests): 100% line and branch.
  No production code changed.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. An auto delivery not taken whole is tested by the STOMP library's own tests; 100% line and branch coverage
