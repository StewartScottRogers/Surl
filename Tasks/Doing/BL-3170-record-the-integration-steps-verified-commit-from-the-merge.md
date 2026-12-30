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
completed:
---
# BL-3170 — Record the integration steps' verified commit from the merge base, not from origin's ref

## Goal

A lane can never record as verified a commit it did not build and test.

## Context

Found by BL-3154. Worktrees share `origin/*` refs, so another lane's fetch can move `origin/factory/phase-1` between the rebase and `$verified = git rev-parse` in "Integration steps" of `.claude/commands/task-run.md`. The "nothing moved" check then passes although it moved; only a rejected push caught it. Use `git merge-base HEAD origin/factory/phase-1`.

## Acceptance criteria

- [ ] The integration steps set the verified commit to the merge base of `HEAD` and `origin/factory/phase-1`, everywhere they record it.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
