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
completed: 2026-12-24
---
# BL-2997 — Give a store change made over AMQP the ID of its exchange

## Goal

A test can tie a bus change to the AMQP request that made it.

## Context

Found by BL-2991 by reading the code: `Amqp0BrokerConnection` and `Amqp1ContainerConnection` call `bus.Connect(accountName)` and `bus.PublishToQueue` with no `BusExchange`, so their bus changes carry a null `ExchangeId`.

## Acceptance criteria

- [x] A named test that failed before the fix shows an AMQP 0-9-1 and an AMQP 1.0 publish recording bus changes with the ID of their exchange.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- Each broker makes its `BusConnection` with `BusExchange.Of(context)` and passes the same exchange to its direct
  `PublishToQueue`. An AMQP connection is one exchange for its whole life, so nothing changes it later.
- Which exchange a change names:
  - A publish, including a `tx.commit` or an AMQP 1.0 transaction's commit: the publishing connection's, the one that
    made the change. A transaction's messages are stored only at the commit, which the same connection sends.
  - Ack, reject, discard, purge, queue declare, delete and durable subscriptions: the connection that asked.
  - A delivery to a consumer: whoever's request caused it, so the publisher's when a publish did and the consumer's when
    its consume, settlement or credit did (the bus's rule, unchanged).
  - Requeue on channel or connection close: the requeue itself raises no store change; what the close causes (a
    redelivery, an exclusive or auto-delete queue deleted) names the closing connection, whose end caused it.
  - An expired message dropped: the request that found it.
  - Dead-lettering: neither broker has it.
- Tests: `Amqp0BrokerConnectionTests.ExchangeNaming` and `Amqp1ContainerConnectionTests.ExchangeNaming`. All 7 new test
  cases compiled and failed on unnamed changes before the fix.
- Coverage measured with the solution's collector: Surl.Extended.Protocol.Amqp0.UnitLibrary 100% line and branch (479
  tests), Surl.Extended.Protocol.Amqp1.UnitLibrary 100% line and branch (1071 tests).

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. A bus change made over AMQP 0-9-1 or AMQP 1.0 names the exchange that made it
