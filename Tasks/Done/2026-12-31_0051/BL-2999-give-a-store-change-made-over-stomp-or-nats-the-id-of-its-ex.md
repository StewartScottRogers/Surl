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
completed: 2026-12-24
---
# BL-2999 — Give a store change made over STOMP or NATS the ID of its exchange

## Goal

A test can tie a bus change to the STOMP or NATS request that made it.

## Context

Found by BL-2991 by reading the code: `StompServerConnection` and `NatsServerConnection` call `bus.Connect(account)`, and `StompServerConnection.Routing.cs` calls `bus.PublishToQueue`, with no `BusExchange`, so their bus changes carry a null `ExchangeId`.

## Acceptance criteria

- [x] A named test that failed before the fix shows a STOMP send and a NATS publish recording bus changes with the ID of their exchange.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- Which exchange a change names. Both servers make their `BusConnection` with `BusExchange.Of(context)`; an
  exchange is one connection for its whole life. STOMP's direct `PublishToQueue` passes the same exchange.
  - STOMP SEND, to a topic or a queue (queue declared, enqueued): the sending connection's.
  - STOMP SUBSCRIBE (queue declared, message delivered to the new consumer): the subscribing connection's. An `auto`
    acknowledgement, made once the MESSAGE is written: the same, the consumer's.
  - STOMP ACK and NACK (acknowledged, or dropped, and any redelivery): the settling connection's.
  - STOMP COMMIT: the committing connection's, on every held SEND and ACK/NACK. BEGIN and ABORT change nothing.
  - STOMP UNSUBSCRIBE, DISCONNECT or a lost connection: the requeue raises no change; the redelivery it causes names
    the connection that ended.
  - NATS PUB and HPUB (published, enqueued, delivered): the publisher's. SUB, UNSUB and the connection's end change
    nothing on the bus (no queues, no retained messages). The server has no JetStream.
  - A delivery names whoever's request caused it (the bus's rule, unchanged).
- Tests: `StompServerConnectionTests.ExchangeNaming` (6) and `NatsServerConnectionTests.ExchangeNaming` (PUB and HPUB).
  All 8 compiled and failed on a null exchange ID before the fix. `StompTestSession.StartAsync` takes an exchange ID.
- Coverage measured with the solution's collector: Surl.Extended.Protocol.Stomp.UnitLibrary 100% line and branch (262
  tests), Surl.Extended.Protocol.Nats.UnitLibrary 100% line and branch (268 tests).

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. A bus change made over STOMP or NATS names the exchange of the request that made it
