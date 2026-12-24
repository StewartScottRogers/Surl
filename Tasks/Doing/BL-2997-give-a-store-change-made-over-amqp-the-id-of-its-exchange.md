---
id: BL-2997
title: Give a store change made over AMQP the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2995]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-2997 — Give a store change made over AMQP the ID of its exchange

## Goal

A test can tie a bus change to the AMQP request that made it.

## Context

Found by BL-2991 by reading the code: `Amqp0BrokerConnection` and `Amqp1ContainerConnection` call `bus.Connect(accountName)` and `bus.PublishToQueue` with no `BusExchange`, so their bus changes carry a null `ExchangeId`.

## Acceptance criteria

- [ ] A named test that failed before the fix shows an AMQP 0-9-1 and an AMQP 1.0 publish recording bus changes with the ID of their exchange.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
