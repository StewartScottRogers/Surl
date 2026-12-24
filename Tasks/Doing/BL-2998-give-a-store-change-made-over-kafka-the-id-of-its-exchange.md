---
id: BL-2998
title: Give a store change made over Kafka the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2995]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-2998 — Give a store change made over Kafka the ID of its exchange

## Goal

A test can tie a bus change to the Kafka request that made it.

## Context

Found by BL-2991 by reading the code: `KafkaProduceAnswerer` and `KafkaFetchAnswerer` call `bus.Connect(account)`, and `KafkaCreateTopicsAnswerer`, `KafkaMetadataAnswerer` and `KafkaProduceAnswerer` call `bus.CreateLog`, with no `BusExchange`, so their bus changes carry a null `ExchangeId`.

## Acceptance criteria

- [ ] A named test that failed before the fix shows a Kafka produce and a topic creation recording bus changes with the ID of their exchange.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
