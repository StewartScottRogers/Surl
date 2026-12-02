---
id: BL-2316
title: Test that the Kafka broker bounds every limit refusal's write by one second
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Surl.Extended.Protocol.Kafka.UnitTests, Surl.Composition.UnitTests]
requirement: NFR-017
created: 2026-12-02
completed: 2026-12-02
---
# BL-2316 — Test that the Kafka broker bounds every limit refusal's write by one second

## Goal

The Kafka broker has a test that stalls the client's reads at each limit of ADR-0006 section 5 and shows the refusal write is bounded by one second on the exchange's `TimeProvider`, then a graceful close.

## Context

Filed by BL-2315: its spanning test lists this server as a known gap (NFR-017). Start from `StalledWriteConnection` in the HTTP, WebSocket and HTTP proxy test projects and fix the server if the write is unbounded; remove the server from the gap list in `LimitRefusalWriteDeadlineCoverageTests`.

## Acceptance criteria

- [x] A test in `Surl.Extended.Protocol.Kafka.UnitTests` fails when the refusal write at any limit takes more than one second on the fake clock.

- [x] The server moves from the gap list to the coverage table in `LimitRefusalWriteDeadlineCoverageTests`.

## Notes

Kafka's only limit refusal that writes is a Produce answer carrying error 10 (MESSAGE_TOO_LARGE: record past the bus limit or a batch past the decompression bound); a request size past the limit writes nothing. That answer now has a one-second write deadline on the exchange clock (KafkaAnswer.RespondRefusingALimit), closing without abort on a stalled peer. Ordinary answers stay unbounded.

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Kafka limit refusal write bounded by one second and tested
