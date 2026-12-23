---
id: BL-2959
title: Write the removal of a queue message the WebSocket STOMP subprotocol delivers to an ack:auto subscriber to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2959 — Write the removal of a queue message the WebSocket STOMP subprotocol delivers to an ack:auto subscriber to the data directory

## Goal

A durable queue message delivered to an `ack:auto` subscriber over `v12.stomp` is not delivered again after a restart.

## Context

Found by reading while doing BL-2958. `StompSession` acknowledges an `auto` delivery after `SendAsync` (`StompSession.cs`) and saves the bus only as a frame takes effect, so the removal stays in memory until something saves again. No test shows it yet. BL-2958 fixed the same fault in `stomp://`: acknowledge, then `SaveChangesAsync(CancellationToken.None)`, once the message was sent, noting `StorageFailed`.

## Acceptance criteria

- [x] A unit test with no network delivers a durable queue message to an `ack:auto` subscriber, restarts over the bus files and finds the queue empty.

## Notes

- Proven first: `StompBusFilesTests.ReceiveMessageAsync_AQueueMessageDeliveredToAnAutoSubscriber_ARestartFindsTheQueueEmpty` failed before the change.
- `SendTextAsync` completes once the connection took the frames, but also when it drops the message because a close was decided. Session-decided closes now stop deliveries; exchange-decided ones are BL-2962.
- Measured: 100% line and branch coverage, no failing member (worst CRAP 9).

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. A queue message v12.stomp delivers to an ack:auto subscriber is not delivered again after a restart
