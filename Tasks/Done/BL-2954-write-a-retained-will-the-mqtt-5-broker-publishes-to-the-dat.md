---
id: BL-2954
title: Write a retained Will the MQTT 5 broker publishes to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2954 — Write a retained Will the MQTT 5 broker publishes to the data directory

## Goal

A retained Will the MQTT 5 broker publishes is in the data directory, so it is there after a restart.

## Context

Found while doing BL-2951. `Mqtt5BrokerConnection.SettleWill` and `Mqtt5BrokerState.PublishWill` (a delayed Will) publish to the message bus and never call `MessageBus.SaveChangesAsync`; only `Mqtt5BrokerConnection.PublishAsync` saves. Found by reading; no test shows it yet. A Will published as the server stops matters most, since no later save follows.

## Acceptance criteria

- [x] A unit test with no network publishes a retained Will, with and without a Will Delay Interval, and reads it back from the bus files.

## Notes

Proved first: four tests in `Mqtt5WillPersistenceTests` failed against the old code (lost connection, shutdown, delay passing, Clean Start settling). Now every published Will goes through `Mqtt5BrokerState.PublishWillAsync`, which saves without cancellation; `PUBLISH` uses the same `SaveBusChangesAsync`. Measured: 100% line, 100% branch, 0 failing of 440 members, worst CRAP 8.
A Will still waiting out its delay when the server stops is not published or persisted (sessions are memory only); a delayed Will's save, started by its timer, is awaited by nothing.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. A published MQTT 5 Will, immediate or delayed, is written to the bus's files and survives a restart.
