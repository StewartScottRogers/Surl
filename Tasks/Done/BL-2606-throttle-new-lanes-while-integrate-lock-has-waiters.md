---
id: BL-2606
title: Throttle new lanes while integrate.lock has waiters
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2603]
touches: [CLAUDE.md, .claude/commands/task-run.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2606 — Throttle new lanes while integrate.lock has waiters

## Goal

The coordinator starts a new lane only while few lanes are waiting for the integrate lock.

## Context

ADR-0202 Amendment 1 (BL-2603): with up to 9 lanes and about 73 dotnet processes, one in-lock build took 9 min 23 s and the lock was busy about two thirds of the batch. The 9-lane cap in root CLAUDE.md stays Stewart's; this is a coordinator rule below it: start no new lane while 3 or more lanes wait for the lock, and take the lock for the coordinator's own pushes. Record it under 'Dark factory - Limits' and in task-run.md.

## Acceptance criteria

- [x] Root CLAUDE.md 'Dark factory - Limits' says a new lane starts only while fewer than 3 lanes wait for the integrate lock, and that the coordinator takes the lock for its own pushes to factory/phase-1.
- [x] The 9-subagent and 64 GB caps are unchanged.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Throttle rule in CLAUDE.md, task-run.md and ADR-0202 Amendment 3
