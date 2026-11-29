---
id: BL-2076
title: Decide whether the hosts or FR-061 are wrong about resetting one store at a time
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Product/Requirements.md, Documentation/Planning/Decisions]
requirement: FR-061
created: 2026-11-28
completed: 2026-11-29
---
# BL-2076 — Decide whether the hosts or FR-061 are wrong about resetting one store at a time

## Goal

An ADR decides whether `Surl.Api`, `Surl.Mcp` and the control endpoint gain a one-store reset, snapshot and restore or FR-061 stops claiming it, and the follow-up work is filed.

## Context

Found while working BL-2034 (2026-11-28). FR-061 says stores are reset, snapshotted and restored "one at a time or all together" through all three hosts. `SurlServer`, `reset_server` and the control endpoint's `ComposedControlTarget` act only on all stores together; `ComposedStores.ResetAsync(StoreKind, ...)` is called by no host (search of `Application/` outside tests). CLAUDE.md says nothing is left out because it is hard; ADR-0124 decision 3 is the design.
ADR-0167 Amendment 4, point 4 (BL-2059), leaves a sessions-only reset to this task and asks it to weigh that with a
content store on disk no public reset reaches any store, those held in memory included.

## Acceptance criteria

- [x] An ADR marked "Decided by Claude under Stewart's delegation" states the choice and why.
- [x] FR-061 is true of the code as it is, with any unbuilt part written as intent.
- [x] If the hosts are to gain the members, tasks for them are on the board.

## Notes

- Choice (ADR-0195): the hosts gain it and FR-061 keeps the claim. Each host takes an optional set of stores; absent
  means every store, as today; a named store on disk still refuses. Why: a stand-in is controllable, and today a store
  on disk leaves no public reset for the stores held in memory (sessions among them).
- A reset or restore of exactly one of the mail store and the accounts also brings the mail store's owners into line
  with the account book (ADR-0195 decision 4).
- Follow-up: BL-2284 to BL-2290. BL-2287 touches four projects because the `IControlTarget` change cannot land in one
  library alone. BL-2104 already waits on this task and keeps the ADR-0158 note.
- Current behaviour was established by reading the source; no code changed.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. ADR-0195 decides the hosts gain reset, snapshot and restore of a chosen set of stores; FR-061 matches the code; BL-2284 to BL-2290 filed
