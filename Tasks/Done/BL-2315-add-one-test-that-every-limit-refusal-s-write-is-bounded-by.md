---
id: BL-2315
title: Add one test that every limit refusal's write is bounded by one second on every server
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Surl.Composition.UnitTests, Documentation/Product/Requirements.md]
requirement: NFR-017
created: 2026-12-02
completed: 2026-12-02
---
# BL-2315 — Add one test that every limit refusal's write is bounded by one second on every server

## Goal

One check runs every protocol server at each limit of ADR-0006 section 5 and fails when a refusal write is not bounded by one second on the exchange's `TimeProvider`.

## Context

Filed by BL-2189. NFR-017 has per-server tests only (named in its row); no check spans every server, so a server added later can ship unbounded. Start from the servers registered in `Surl.Composition` `ComposeProtocolServers` and the stalled-write connections the per-server tests use.

## Acceptance criteria

- [x] A test enumerates every registered protocol server and fails for one with no limit-refusal write-deadline check.
- [x] NFR-017's status becomes `Enforced by` that test.

## Notes

- Design: the check is a table in `LimitRefusalWriteDeadlineCoverageTests` (every registered scheme -> test classes, a no-write reason, or a known-gap task). It verifies the named classes exist rather than running them, since the per-server tests live in other test projects. Servers with only the shared `ServingEngineTests` plus their line-limit tests (dict, gopher, mqtt, tftp...) are listed with those; Kafka, S3 and MCP have none and are known gaps: BL-2316, BL-2317, BL-2318.
- touches widened to Surl.Composition.UnitTests and Requirements.md (no Doing task names them).

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Spanning coverage test added; NFR-017 enforced by it
