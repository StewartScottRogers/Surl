---
id: BL-3000
title: Give a bus change made over Redis or a WebSocket subprotocol the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2995]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-3000 — Give a bus change made over Redis or a WebSocket subprotocol the ID of its exchange

## Goal

A test can tie a bus change to the Redis or WebSocket subprotocol request that made it.

## Context

Found by BL-2991 by reading the code: `RedisPubSub` (`bus.Publish`, `bus.Connect`) and the `graphql-transport-ws`, STOMP and WAMP WebSocket subprotocols (`bus.Connect(context.Account)`, `bus.PublishToQueue`) pass no `BusExchange`, so their bus changes carry a null `ExchangeId`. Redis keyspace changes already name theirs.

## Acceptance criteria

- [ ] A named test that failed before the fix shows a Redis `PUBLISH` recording its bus change with the ID of its exchange.
- [ ] A named test that failed before the fix shows the same for a publish through each of the three WebSocket subprotocols.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
