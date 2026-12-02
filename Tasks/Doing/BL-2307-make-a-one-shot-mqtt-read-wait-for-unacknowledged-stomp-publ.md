---
id: BL-2307
title: Make a one-shot MQTT read wait for unacknowledged STOMP publishes
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests, Documentation/Planning/Decisions/ADR-0100-the-stores-synergetic-protocols-share-files-mail-the-message-bus-and-accounts.md]
requirement: none
created: 2026-12-02
completed:
---
# BL-2307 — Make a one-shot MQTT read wait for unacknowledged STOMP publishes

## Goal

A message published over STOMP with a `SEND` without a `receipt` header is on the bus before a later connection's one-shot MQTT `SUBSCRIBE` is answered, or ADR-0100 decision 3.11 states why STOMP need not join.

## Context

Split from BL-2132. BL-2117 (ADR-0100 decision 3.11): a one-shot MQTT `SUBSCRIBE` waits for earlier connections that joined `MessageBus.PublishingConnections`; only `mqtt`, `mqtts` and the MQTT 5 broker join. Copy how `MqttPacketReader` / `Mqtt5PacketReader` wrap each client read in `PublishingConnectionProgress.CountAsCaughtUpWhileAsync` and how the server holds `bus.PublishingConnections.Join()` for the connection. Only the library named in `touches` changes; update ADR-0100's "Publishers over other protocols do not join" line for this server.

## Acceptance criteria

- [ ] A unit test shows a STOMP connection joins and counts as caught up only while it waits for its client, or ADR-0100 decision 3.11 states why its publishes need no wait.
- [ ] If it joins: a unit test publishes with a `SEND` without a `receipt` header, then reads one-shot over MQTT with no clock advance and receives the message.
- [ ] The library keeps its coverage, complexity and CRAP gates; `dotnet build` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Backlog. Lane 4 could not integrate: fast tests failed twice (Surl.Extended.Protocol.Nats.UnitTests failed; then Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered) after rebasing onto the other lanes' work. The work is on branch factory/BL-2307-lane-4-20261202-082039; start with git cherry-pick --no-commit factory/BL-2307-lane-4-20261202-082039 and fix it.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Backlog. Lane 2 could not integrate: fast tests failed twice (Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered; then Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered) after rebasing onto the other lanes' work. The work is on branch factory/BL-2307-lane-2-20261202-082039; start with git cherry-pick --no-commit factory/BL-2307-lane-2-20261202-082039 and fix it.
- 2026-12-02: Backlog -> Doing.
