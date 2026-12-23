---
id: BL-2958
title: Write the removal of a queue message STOMP delivers to an ack:auto subscriber to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2958 — Write the removal of a queue message STOMP delivers to an ack:auto subscriber to the data directory

## Goal

A durable queue message already delivered to an `ack:auto` STOMP subscriber is not delivered again after a restart.

## Context

Found while doing BL-2955. `StompServerConnection` saves the bus after each frame it receives, but a message it delivers to an `ack:auto` subscriber after that save leaves the queue in memory only, until something saves again. Found by reading; no test shows it yet. Check whether `Surl.WebSocketSubprotocol.Stomp.UnitLibrary` does the same, and file a task for it if so.

## Acceptance criteria

- [x] A unit test with no network delivers a durable queue message to an `ack:auto` subscriber, restarts over the bus files and finds the queue empty.

## Notes

- Proven first by `ServeAsync_AQueueMessageDeliveredToAnAutoSubscriber_ARestartFindsTheQueueEmpty` (failed: the message was still in the queue after a restart).
- `auto` now acknowledges in the outbox's writer, after the transport took the MESSAGE (ADR-0118 decision 5: acknowledged when written), then saves the bus without cancellation. An `auto` consumer is stopped when its subscription ends and disposed behind the writes already queued, so an unwritten MESSAGE stays in its queue.
- AMQP 0-9-1 (no-ack consumers) and AMQP 1.0 (settlements) have the same fault: BL-2960, BL-2961. The WebSocket STOMP subprotocol too: BL-2959.
- Measured: 100% line and branch coverage of `Surl.Extended.Protocol.Stomp.UnitLibrary`; 253 tests.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. stomp:// writes the removal of a queue message delivered to an ack:auto subscriber once the transport took its MESSAGE
