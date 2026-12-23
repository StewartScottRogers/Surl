---
id: BL-2956
title: Write topics Kafka creates and offsets it commits to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2956 — Write topics Kafka creates and offsets it commits to the data directory

## Goal

A topic Kafka's CreateTopics makes and an offset its OffsetCommit commits are in the data directory, so they are there after a restart.

## Context

Found while doing BL-2955, which saves the bus after a Produce only. `KafkaCreateTopicsAnswerer` (`MessageBus.CreateLog`) and `KafkaOffsetCommitAnswerer` (`CommitOffset`) call no `SaveChangesAsync`, so both are written only if something saves later. Found by reading; no test shows it yet. Save without cancellation and before the response, as `KafkaProduceAnswerer` does.

## Acceptance criteria

- [x] A unit test with no network creates a topic, and another commits an offset, and each reads it back from the bus files.

## Notes

- KafkaBusFilesTests (10 cases) failed 10 of 10 before the fix and pass after it.
- Metadata auto-creation had the same one-line fault (CreateLog, no save) and is fixed here. Produce already saved. Kafka serves no DeleteTopics, DeleteGroups, OffsetDelete or transaction APIs; group membership and producer state are not bus files.
- KafkaBusFiles.SaveChangesAsync is the one save every answerer shares. Kafka library coverage: 100% line, 100% branch.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. Kafka CreateTopics, OffsetCommit and Metadata auto-creation now write to the bus files before answering
