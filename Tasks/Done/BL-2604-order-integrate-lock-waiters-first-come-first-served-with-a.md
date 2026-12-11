---
id: BL-2604
title: Order integrate.lock waiters first-come-first-served with a ticket queue
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2603]
touches: [.claude/commands/task-run.md, .claude/skills/task-board/integrate-queue.ps1]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2604 — Order integrate.lock waiters first-come-first-served with a ticket queue

## Goal

A lane waiting for the integrate lock is served in the order it asked, not by whichever retry lands first.

## Context

ADR-0202 Amendment 1 (2026-12-11, BL-2603) measured the 2026-12-10/11 batch: retrying every 20 seconds gave no order, and BL-2581, BL-2598 and BL-2583 waited about 55, 40 and 30 minutes while later arrivals went first. Design: a ticket is a directory <repo>.lanes\integrate.queue\<yyyyMMddHHmmssfff>-<task id>; a lane takes the lock only while its ticket is the oldest, and removes its ticket when it holds the lock, when it gives up, or when it aborts. A ticket whose lane is gone is detectable by age, so the script offers a way to remove a stale one. Keep the lock acquire itself unchanged (plain New-Item without -Force, foreground, no loop or background job).

## Acceptance criteria

- [x] A script .claude/skills/task-board/integrate-queue.ps1 takes a ticket, says whether it is the oldest, and removes one; it has no background loop.
- [x] The 'Integration steps' block in .claude/commands/task-run.md says to take a ticket before step B, to acquire the lock only when the ticket is the oldest, and to remove the ticket with the lock.
- [x] A demonstration in Notes: three tickets taken in a known order are served in that order.

## Notes

Design in ADR-0202 Amendment 2. Demonstration (real script, temporary queue, tickets taken A, B, C 20 ms apart, asked in the order C, B, A):

```
...-BL-C: NO 3 of 3
...-BL-B: NO 2 of 3
...-BL-A: YES
after A and B removed, C: YES
```

`integrate-queue.ps1 selftest` (8 checks) ends SELFTEST PASSED. Only Markdown and .ps1 files changed, so the build and fast suite were skipped.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Ticket queue integrate-queue.ps1, task-run block and ADR-0202 Amendment 2
