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
completed:
---
# BL-2954 — Write a retained Will the MQTT 5 broker publishes to the data directory

## Goal

A retained Will the MQTT 5 broker publishes is in the data directory, so it is there after a restart.

## Context

Found while doing BL-2951. `Mqtt5BrokerConnection.SettleWill` and `Mqtt5BrokerState.PublishWill` (a delayed Will) publish to the message bus and never call `MessageBus.SaveChangesAsync`; only `Mqtt5BrokerConnection.PublishAsync` saves. Found by reading; no test shows it yet. A Will published as the server stops matters most, since no later save follows.

## Acceptance criteria

- [ ] A unit test with no network publishes a retained Will, with and without a Will Delay Interval, and reads it back from the bus files.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
