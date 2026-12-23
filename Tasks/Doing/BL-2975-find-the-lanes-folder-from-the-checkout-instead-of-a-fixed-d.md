---
id: BL-2975
title: Find the lanes folder from the checkout instead of a fixed drive path
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2974]
touches: [.claude/skills/task-board/integrate-queue.ps1, .claude/commands/task-run.md, CLAUDE.md]
requirement: none
created: 2026-12-23
completed:
---
# BL-2975 — Find the lanes folder from the checkout instead of a fixed drive path

## Goal

The integration queue and lock work in a checkout at any path, from the main checkout and from every worktree of it.

## Context

`integrate-queue.ps1` defaults `-QueueRoot` to `Z:\repos\Surl.lanes\integrate.queue`, and `task-run.md` and `CLAUDE.md` spell out `Z:\repos\Surl.lanes\integrate.lock`. The folder is `<main checkout>.lanes`, beside the main checkout; `git rev-parse --path-format=absolute --git-common-dir` gives the same main checkout from any worktree. On the present computer the result must be the same folder as today, so lanes started before and after agree. Give the lock its own actions in the script (acquire without `-Force`, release only by the holder) so no brief needs a path. A failed acquire must stay visible (ADR-0202).

## Acceptance criteria

- [ ] `git grep -i "Z:[\\/]repos"` finds nothing in `CLAUDE.md`, `.claude/` or a script except as a worked example in a comment.
- [ ] The script's `selftest` covers finding the folder from a main checkout and from a worktree, in a path with a space, and acquiring, refusing and releasing the lock.
- [ ] The block in `task-run.md` holds no machine path, and ADR-0202 has an amendment saying so.

## Notes

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
