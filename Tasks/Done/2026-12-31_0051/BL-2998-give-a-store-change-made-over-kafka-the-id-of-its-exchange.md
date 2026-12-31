---
id: BL-2998
title: Give a store change made over Kafka the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2995]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests, Protocols/Messaging/Surl.MessageBus.UnitLibrary, Protocols/Messaging/Surl.MessageBus.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2998 — Give a store change made over Kafka the ID of its exchange

## Goal

A test can tie a bus change to the Kafka request that made it.

## Context

Found by BL-2991 by reading the code: `KafkaProduceAnswerer` and `KafkaFetchAnswerer` call `bus.Connect(account)`, and `KafkaCreateTopicsAnswerer`, `KafkaMetadataAnswerer` and `KafkaProduceAnswerer` call `bus.CreateLog`, with no `BusExchange`, so their bus changes carry a null `ExchangeId`.

## Acceptance criteria

- [x] A named test that failed before the fix shows a Kafka produce and a topic creation recording bus changes with the ID of their exchange.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- Which exchange a change names (all `BusExchange.Of(context)`, the request's own):
  - Produce: the producing connection's, on the automatic topic creation (`CreateLog`) and on the batch published
    through its `BusConnection`, so also on the queue copies, retention drops and subscriber deliveries it causes.
  - Fetch: its waiting `BusConnection` is named too, but it changes nothing on the bus (it subscribes without retained
    messages); a delivery to it names the producer's exchange (the bus's rule), so no test can tell this one apart.
  - CreateTopics: the request that asked for the topic.
  - Metadata that creates a topic by naming it: the Metadata request, which caused the creation.
  - OffsetCommit: the committing request, on the change and on an out-of-space fault.
  - Consumer groups raise no bus change other than OffsetCommit's. Transactions are not served (a
    `transactional_id` is refused), and neither is topic or group deletion.
- `MessageBus` had no way to name the exchange of a commit, so `CommitOffset(..., BusExchange?)` was added to
  Surl.MessageBus.UnitLibrary, and both its projects to `touches`.
- Tests: `KafkaExchangeNamingTests` (4) compiled and failed on a null exchange ID before the fix;
  `MessageBusExchangeNamingTests.CommitOffset_GivenAnExchange_PutsItsIdOnTheChangeAndWithoutOnePutsNull` covers the new
  overload. `KafkaOffsetCommitAnswererTests` pinned a null ID and now pins the exchange's.
- Coverage measured with the solution's collector: Surl.Extended.Protocol.Kafka.UnitLibrary 100% line and branch (649
  tests), Surl.MessageBus.UnitLibrary 100% line and branch (748 tests).

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. A bus change made over Kafka, committed offsets included, names the exchange of the request that made it
