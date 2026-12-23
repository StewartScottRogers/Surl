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
completed:
---
# BL-2958 — Write the removal of a queue message STOMP delivers to an ack:auto subscriber to the data directory

## Goal

A durable queue message already delivered to an `ack:auto` STOMP subscriber is not delivered again after a restart.

## Context

Found while doing BL-2955. `StompServerConnection` saves the bus after each frame it receives, but a message it delivers to an `ack:auto` subscriber after that save leaves the queue in memory only, until something saves again. Found by reading; no test shows it yet. Check whether `Surl.WebSocketSubprotocol.Stomp.UnitLibrary` does the same, and file a task for it if so.

## Acceptance criteria

- [ ] A unit test with no network delivers a durable queue message to an `ack:auto` subscriber, restarts over the bus files and finds the queue empty.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
