---
id: BL-2983
title: Show each lane's current step and a live heartbeat on the board page
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/skills/task-board/publish-board.ps1, .claude/commands/task-run.md, CLAUDE.md, Documentation/Wiki/Running-The-Repository.md, Documentation/Planning/Decisions/ADR-0029-the-live-task-board-page-reads-the-task-tree-and-a-board-branch-status-json.md]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2983 — Show each lane's current step and a live heartbeat on the board page

## Goal

The board page shows every task in `Doing` with what is being done on it now, and stays current for as long as the coordinating session lives.

## Context

Stewart, 2026-12-23: keep the board and the lanes up to date with every change to tasks, because they manage the work from it. Subagent lanes write no heartbeat files, so `publish-board.ps1` gave every lane the step `subagent`, and it ran only when the coordinator remembered: on 2026-12-23 the page still showed 2026-12-22, with no lanes, while BL-2980 and BL-2982 were being worked on. The page marks a lane stale after 10 minutes without a heartbeat (ADR-0029).

## Acceptance criteria

- [x] `publish-board.ps1 -Id <ID> -Step "<text>"`, run from the main checkout or a worktree, records a lane's step and publishes it at once.
- [x] `publish-board.ps1 -Watch` republishes every few minutes, and a watch left behind by its session ends by itself within two hours.
- [x] A lane with no recorded step says so rather than claiming one, and a task that leaves `Doing` leaves no lane or step behind.
- [x] `CLAUDE.md`, `task-run.md` and the wiki say when to do this, and `status.json` stays at schema 1.

## Notes

Tried against the real board: no step recorded, a step from the main checkout and from a worktree, a task not in Doing, a missing step text, a leftover step of a finished task, and a watch that republished by itself after 4 minutes. The two-hour end was read in the code, not waited for. Fast suite: 106 projects, 40,470 passed, 0 failed, 12 skipped.

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. The board page shows each lane's recorded step and a heartbeat every 4 minutes
