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
completed:
---
# BL-2956 — Write topics Kafka creates and offsets it commits to the data directory

## Goal

A topic Kafka's CreateTopics makes and an offset its OffsetCommit commits are in the data directory, so they are there after a restart.

## Context

Found while doing BL-2955, which saves the bus after a Produce only. `KafkaCreateTopicsAnswerer` (`MessageBus.CreateLog`) and `KafkaOffsetCommitAnswerer` (`CommitOffset`) call no `SaveChangesAsync`, so both are written only if something saves later. Found by reading; no test shows it yet. Save without cancellation and before the response, as `KafkaProduceAnswerer` does.

## Acceptance criteria

- [ ] A unit test with no network creates a topic, and another commits an offset, and each reads it back from the bus files.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
