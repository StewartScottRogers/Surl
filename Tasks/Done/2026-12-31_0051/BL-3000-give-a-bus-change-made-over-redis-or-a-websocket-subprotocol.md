---
id: BL-3000
title: Give a bus change made over Redis or a WebSocket subprotocol the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2995]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitTests, Protocols/Http/Surl.WebSocket.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3000 — Give a bus change made over Redis or a WebSocket subprotocol the ID of its exchange

## Goal

A test can tie a bus change to the Redis or WebSocket subprotocol request that made it.

## Context

Found by BL-2991 by reading the code: `RedisPubSub` (`bus.Publish`, `bus.Connect`) and the `graphql-transport-ws`, STOMP and WAMP WebSocket subprotocols (`bus.Connect(context.Account)`, `bus.PublishToQueue`) pass no `BusExchange`, so their bus changes carry a null `ExchangeId`. Redis keyspace changes already name theirs.

## Acceptance criteria

- [x] A named test that failed before the fix shows a Redis `PUBLISH` recording its bus change with the ID of its exchange.
- [x] A named test that failed before the fix shows the same for a publish through each of the three WebSocket subprotocols (`graphql-transport-ws` publishes nothing: see Notes).
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- Which exchange a change names (each the one whose request made it):
  - Redis `PUBLISH`: the publishing connection's, on the topic's publish and the queue copies and deliveries it causes.
    A subscriber's bus connection is named too, but `SUBSCRIBE` reads no retained message, so it changes nothing.
  - STOMP over WebSocket: the upgrade's, on SEND (queue declared, enqueued), SUBSCRIBE (queue declared, delivery),
    ACK, NACK, COMMIT, an `auto` acknowledgement, and what the session's end causes.
  - WAMP `PUBLISH`: the upgrade's. SUBSCRIBE, UNSUBSCRIBE and the session's end change nothing.
  - `graphql-transport-ws`: the subprotocol has no publish. Its one bus change is a `query` or `mutation` dropping an
    expired retained message it reads, named for the upgrade's exchange; the test shows that instead of a publish.
  - A delivery names whoever's request caused it (the bus's rule, unchanged).
- A `BusExchange` needs the listen URL, which `WebSocketSubprotocolContext` did not carry, so it gained `ListenUrl`
  (passed by `Surl.Protocol.Ws`; ADR-0225 Log). Those projects were added to `touches`.
- Tests: `RedisPublishExchangeNamingTests`, `StompExchangeNamingTests` (2), `WampExchangeNamingTests` and
  `GraphqlTransportWsExchangeNamingTests` compiled and failed on a null exchange ID before the fix.
  `WsStompDeliveryTests.Subprotocol_Chosen_IsStartedWithTheExchangesIdAndListenUrlAsReported` was written after it.
- Coverage measured with the solution's collector, each library by its own test project: Redis, Protocol.Ws, Wamp and
  GraphqlTransportWs 100% line and branch; Stomp 100% branch with 2 lines of unchanged code missed
  (`StompSession.cs`, the early return of an auto delivery). `WebSocketSubprotocolContext` is not constructed by
  Surl.WebSocket.UnitTests (as before); Surl.Protocol.Ws.UnitTests covers all of it. All changed lines are covered.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. Redis PUBLISH and the STOMP, WAMP and graphql-transport-ws subprotocols name their exchange on bus changes
