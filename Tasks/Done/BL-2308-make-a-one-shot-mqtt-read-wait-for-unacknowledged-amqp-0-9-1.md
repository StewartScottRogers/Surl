---
id: BL-2308
title: Make a one-shot MQTT read wait for unacknowledged AMQP 0-9-1 publishes
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests, Documentation/Planning/Decisions/ADR-0100-the-stores-synergetic-protocols-share-files-mail-the-message-bus-and-accounts.md]
requirement: none
created: 2026-12-02
completed: 2026-12-02
---
# BL-2308 — Make a one-shot MQTT read wait for unacknowledged AMQP 0-9-1 publishes

## Goal

A message published over AMQP 0-9-1 with a `basic.publish` without publisher confirms is on the bus before a later connection's one-shot MQTT `SUBSCRIBE` is answered, or ADR-0100 decision 3.11 states why AMQP 0-9-1 need not join.

## Context

Split from BL-2132. BL-2117 (ADR-0100 decision 3.11): a one-shot MQTT `SUBSCRIBE` waits for earlier connections that joined `MessageBus.PublishingConnections`; only `mqtt`, `mqtts` and the MQTT 5 broker join. Copy how `MqttPacketReader` / `Mqtt5PacketReader` wrap each client read in `PublishingConnectionProgress.CountAsCaughtUpWhileAsync` and how the server holds `bus.PublishingConnections.Join()` for the connection. Only the library named in `touches` changes; update ADR-0100's "Publishers over other protocols do not join" line for this server.

## Acceptance criteria

- [x] A unit test shows a AMQP 0-9-1 connection joins and counts as caught up only while it waits for its client, or ADR-0100 decision 3.11 states why its publishes need no wait.
- [x] If it joins: a unit test publishes with a `basic.publish` without publisher confirms, then reads one-shot over MQTT with no clock advance and receives the message.
- [x] The library keeps its coverage, complexity and CRAP gates; `dotnet build` is clean and the fast tests pass.

## Notes

Joined in Amqp0BrokerConnection; Amqp0FrameReader wraps each client read in CountAsCaughtUpWhileAsync (as BL-2306). ADR-0100 3.11 line updated.

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. AMQP 0-9-1 connections join PublishingConnections; one-shot MQTT read sees unconfirmed basic.publish
