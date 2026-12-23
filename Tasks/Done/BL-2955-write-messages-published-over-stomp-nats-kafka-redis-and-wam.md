---
id: BL-2955
title: Write messages published over STOMP, NATS, Kafka, Redis and WAMP to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2955 — Write messages published over STOMP, NATS, Kafka, Redis and WAMP to the data directory

## Goal

A message published over STOMP (TCP or WebSocket), NATS, Kafka, Redis or WAMP that the bus keeps on disk is in the data directory, so it is there after a restart.

## Context

Found while doing BL-2951. Only the MQTT, MQTT 5, AMQP 0 and AMQP 1 servers call `MessageBus.SaveChangesAsync`; the bus writes nothing by itself, and `MessageBusStoreRegistration.SaveAsync` does nothing at shutdown. So what these servers publish is written only if another server saves later. Found by reading; no test shows it yet. A save for a message already received is not cancelled (BL-2950, BL-2951). Split per server if it is too big for one run.

## Acceptance criteria

- [x] For each of the servers that publishes something the bus persists, a unit test with no network publishes and reads the message back from the bus files.

## Notes

- All six servers publish something the bus persists (every bus publish is appended to its topic's log;
  STOMP also sends to durable queues): STOMP over TCP and WebSocket (SEND, COMMIT), NATS (PUB, HPUB),
  Kafka (Produce), Redis (PUBLISH on a channel that is a bus topic; other channels stay among the
  connections, nothing to write) and WAMP (PUBLISH). Each now saves, never cancelled, before its
  acknowledgement. Tests of each failed before the fix.
- STOMP also saves after every other frame that takes effect, so an ACK's removal from a durable queue
  is written too.
- Measured with Measure-CodeQuality.ps1: all six libraries 100% line, 100% branch, no failing member.
- Filed BL-2956 for Kafka's created topics and committed offsets, which are not messages.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. STOMP, NATS, Kafka, Redis and WAMP publishes are saved to the data directory.
