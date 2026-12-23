---
id: BL-2966
title: Write STOMP over WebSocket redelivered marks to the data directory when a session ends
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2962]
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests]
requirement: none
created: 2026-12-22
completed:
---
# BL-2966 — Write STOMP over WebSocket redelivered marks to the data directory when a session ends

## Goal

A STOMP over WebSocket session that ends without acknowledging a queue message leaves it marked redelivered in the data directory.

## Context

Found by reading in BL-2963's audit. `StompSession.Dispose` and `EndAutoDelivery` call `busConnection.Dispose()`, and nothing saves afterwards, including after `DISCONNECT`, so a delivered and unacknowledged durable message restarts unmarked. Depends on BL-2962, which changes how these sessions are told an exchange dropped. Save without cancellation, noting a failed write.

## Acceptance criteria

- [ ] A unit test with no network subscribes in `client` ack mode to a queue holding a durable message, ends the session without ACK, restarts over the bus files and finds the message redelivered.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
