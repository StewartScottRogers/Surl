---
id: BL-2315
title: Add one test that every limit refusal's write is bounded by one second on every server
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: []
requirement: NFR-017
created: 2026-12-02
completed:
---
# BL-2315 — Add one test that every limit refusal's write is bounded by one second on every server

## Goal

One check runs every protocol server at each limit of ADR-0006 section 5 and fails when a refusal write is not bounded by one second on the exchange's `TimeProvider`.

## Context

Filed by BL-2189. NFR-017 has per-server tests only (named in its row); no check spans every server, so a server added later can ship unbounded. Start from the servers registered in `Surl.Composition` `ComposeProtocolServers` and the stalled-write connections the per-server tests use.

## Acceptance criteria

- [ ] A test enumerates every registered protocol server and fails for one with no limit-refusal write-deadline check.
- [ ] NFR-017's status becomes `Enforced by` that test.

## Notes

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
