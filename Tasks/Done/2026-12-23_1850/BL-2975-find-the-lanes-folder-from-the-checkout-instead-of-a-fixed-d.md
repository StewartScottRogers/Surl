---
id: BL-2975
title: Find the lanes folder from the checkout instead of a fixed drive path
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2974]
touches: [.claude/skills/task-board/integrate-queue.ps1, .claude/commands/task-run.md, CLAUDE.md, Documentation/Planning/Decisions/ADR-0202-integrate-with-a-short-lock-verify-outside-confirm-inside.md, Documentation/Wiki/Running-The-Repository.md, Documentation/Wiki/Dark-Factory-Recipes.md, Documentation/Planning/Project-Split-Plan.md, Documentation/Conformance/CurlPort/Port-Board-Handoff.md, Publish-CurlPort.ps1]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2975 — Find the lanes folder from the checkout instead of a fixed drive path

## Goal

The integration queue and lock work in a checkout at any path, from the main checkout and from every worktree of it.

## Context

`integrate-queue.ps1` defaults `-QueueRoot` to `Z:\repos\Surl.lanes\integrate.queue`, and `task-run.md` and `CLAUDE.md` spell out `Z:\repos\Surl.lanes\integrate.lock`. The folder is `<main checkout>.lanes`, beside the main checkout; `git rev-parse --path-format=absolute --git-common-dir` gives the same main checkout from any worktree. On the present computer the result must be the same folder as today, so lanes started before and after agree. Give the lock its own actions in the script (acquire without `-Force`, release only by the holder) so no brief needs a path. A failed acquire must stay visible (ADR-0202).

## Acceptance criteria

- [x] `git grep -i "Z:[\\/]repos"` finds nothing in `CLAUDE.md`, `.claude/` or a script except as a worked example in a comment.
- [x] The script's `selftest` covers finding the folder from a main checkout and from a worktree, in a path with a space, and acquiring, refusing and releasing the lock.
- [x] The block in `task-run.md` holds no machine path, and ADR-0202 has an amendment saying so.

## Notes

- `integrate-queue.ps1` finds `<main checkout>.lanes` from `git rev-parse --git-common-dir`, with `GIT_DIR`, `GIT_WORK_TREE` and `GIT_COMMON_DIR` removed; `paths` prints the queue and lock without changing anything.
- `acquire` / `release -TaskId`: the holder is the id in `integrate.lock\holder.txt`. The lock is renamed into place with its holder already in it; a lock made by hand is refused both ways.
- Under PowerShell 7 an environment variable set to nothing through `SetEnvironmentVariable` can stay as an empty one, which git rejects, so the script uses `Remove-Item env:`.
- `selftest` passes under Windows PowerShell 5.1 and PowerShell 7. The fixed paths left are the two worked examples in `RunDarkFactory.ps1` comments (retired script).

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. integrate-queue.ps1 finds the lanes folder from the checkout and takes and releases the lock; no brief or script holds a fixed drive path
