---
id: BL-2960
title: Write the removal of a queue message AMQP 0-9-1 delivers to a no-ack consumer to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: none
created: 2026-12-22
completed:
---
# BL-2960 — Write the removal of a queue message AMQP 0-9-1 delivers to a no-ack consumer to the data directory

## Goal

A durable queue message delivered to a `no-ack` `basic.consume` consumer is not delivered again after a restart.

## Context

Found by reading while doing BL-2958. `Amqp0BrokerConnection.Deliver` (`Amqp0BrokerConnection.Consuming.cs`) calls `consumer.Bus.Acknowledge` for a no-ack consumer and saves nothing; the bus is saved only after a frame of this connection is handled, so a delivery made after that (or caused by another connection) stays removed in memory only. No test shows it yet. Write the removal once the delivery was written to the connection, without cancellation, noting a failed write.

## Acceptance criteria

- [ ] A unit test with no network delivers a durable queue message to a no-ack consumer, restarts over the bus files and finds the queue empty.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
