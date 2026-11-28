---
id: BL-2110
title: Keep a message bus restore within MaxQueues beside the queues it keeps
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.MessageBus.UnitLibrary, Protocols/Messaging/Surl.MessageBus.UnitTests, Documentation/Planning/Decisions/ADR-0146-how-the-amqp-1-0-container-serves-transactions-durable-subscriptions-and-source-filters.md]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2110 — Keep a message bus restore within MaxQueues beside the queues it keeps

## Goal

A restore either never leaves the bus holding more than `MaxQueues` queues, or an ADR and the library's docs say when it may.

## Context

- Found while planning BL-2095 (2026-11-28), read in the code, not run.
- `ReplaceQueues` (`MessageBus.SeedResetSnapshot.cs`) keeps each live exclusive or consumed queue the snapshot does
  not hold, and `Refill` then adds every snapshot queue without checking `MaxQueues` (ADR-0006, ADR-0124).

## Acceptance criteria

- [x] A `Surl.MessageBus.UnitTests` test fills the bus to `MaxQueues`, restores a snapshot of other queues while live queues are kept, and pins the decided behaviour.
- [x] An ADR amendment and `Surl.MessageBus.UnitLibrary/CLAUDE.md` state the behaviour.
- [x] `dotnet build -warnaserror` is clean, the fast tests are green, and the library keeps 100% line and branch coverage.

## Notes

- Decided (ADR-0146, Amendment 14): a restore may pass `MaxQueues`, by no more than the live queues it keeps;
  new declares are `TooManyQueues` until the count is below the bound. Why: refusing the restore or removing a
  live queue breaks ADR-0124 (a reset or restore succeeds whatever clients are attached), and dropping snapshot
  queues would make the restore differ from the snapshot. No client call passes the bound.
- No behaviour change: the code already did this. Added `MessageBusRestoreQueueBoundTests` and made the XML docs
  of `Restore` and `MaxQueues` say so.
- The `/feature` stages were done in the session without subagents: there was no code to plan or implement, and
  upstream curl speaks none of the protocols that declare queues, so there is no conformance run.
- Verified 2026-11-28: `dotnet build -warnaserror` 0 warnings; fast tests green in all 83 test projects
  (`Surl.MessageBus.UnitTests` 737 passed); `Surl.MessageBus.UnitLibrary` 100% line, 100% branch, 0 failing
  members; `dotnet format --verify-no-changes` clean on both projects.

## Log

- 2026-11-28: Created.
- 2026-11-28: Renumbered from BL-2103 to BL-2110; an archived task holds BL-2103.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A restore may leave the bus past MaxQueues by the live queues it keeps; ADR-0146 Amendment 14, the library docs and three tests say so.
