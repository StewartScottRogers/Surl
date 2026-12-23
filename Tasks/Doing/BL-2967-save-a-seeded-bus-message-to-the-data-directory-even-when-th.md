---
id: BL-2967
title: Save a seeded bus message to the data directory even when the seeding call is cancelled
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.Stores.UnitLibrary/MessageBusStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/MessageBusStoreOperationsTests.cs]
requirement: none
created: 2026-12-22
completed:
---
# BL-2967 — Save a seeded bus message to the data directory even when the seeding call is cancelled

## Goal

A message seeded into the bus is written to the data directory even when the seeding call's token is cancelled after the bus took it.

## Context

Found by reading in BL-2963's audit. `MessageBusStoreRegistration.SeedPublishAsync` and `SeedEnqueueAsync` change the bus and then save it under the caller's `CancellationToken`, so a cancelled control, `Surl.Api` or MCP seed leaves the message in memory until some other change is saved. Save with `CancellationToken.None`; the `IOException` for a failed write stays.

## Acceptance criteria

- [ ] A unit test in `MessageBusStoreOperationsTests` seeds with a cancelled token on a bus with files, restarts over them and finds the message.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
