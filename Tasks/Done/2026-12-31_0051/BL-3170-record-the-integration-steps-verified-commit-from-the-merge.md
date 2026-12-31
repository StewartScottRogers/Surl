---
id: BL-3170
title: Record the integration steps' verified commit from the merge base, not from origin's ref
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [.claude/commands/task-run.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3170 — Record the integration steps' verified commit from the merge base, not from origin's ref

## Goal

A lane can never record as verified a commit it did not build and test.

## Context

Found by BL-3154. Worktrees share `origin/*` refs, so another lane's fetch can move `origin/factory/phase-1` between the rebase and `$verified = git rev-parse` in "Integration steps" of `.claude/commands/task-run.md`. The "nothing moved" check then passes although it moved; only a rejected push caught it. Use `git merge-base HEAD origin/factory/phase-1`.

## Acceptance criteria

- [x] The integration steps set the verified commit to the merge base of `HEAD` and `origin/factory/phase-1`, everywhere they record it.

## Notes

- Step A3 is the only place the integration steps record it. Outside `touches`, so reported and not changed: `.claude/skills/verify/SKILL.md` still says to note `git rev-parse origin/factory/phase-1` as the verified base; `$verified` and `$ticket` do not survive between separate PowerShell tool calls; step D's equality of `origin/factory/phase-1` and `HEAD` reads a push as failed if a later push has landed on top.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The integration steps record the verified commit from the merge base, so another lane's fetch cannot move it.
