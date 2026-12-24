---
id: BL-2999
title: Give a store change made over STOMP or NATS the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2995]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-2999 — Give a store change made over STOMP or NATS the ID of its exchange

## Goal

A test can tie a bus change to the STOMP or NATS request that made it.

## Context

Found by BL-2991 by reading the code: `StompServerConnection` and `NatsServerConnection` call `bus.Connect(account)`, and `StompServerConnection.Routing.cs` calls `bus.PublishToQueue`, with no `BusExchange`, so their bus changes carry a null `ExchangeId`.

## Acceptance criteria

- [ ] A named test that failed before the fix shows a STOMP send and a NATS publish recording bus changes with the ID of their exchange.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
