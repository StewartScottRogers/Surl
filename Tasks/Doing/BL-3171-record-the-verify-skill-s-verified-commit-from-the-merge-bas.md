---
id: BL-3171
title: Record the verify skill's verified commit from the merge base, not from origin's ref
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [.claude/skills/verify/SKILL.md]
requirement: none
created: 2026-12-30
completed:
---
# BL-3171 — Record the verify skill's verified commit from the merge base, not from origin's ref

## Goal

`/verify` never records as verified a commit it did not build and test.

## Context

Found by BL-3170, which fixed the same flaw in `.claude/commands/task-run.md`. `.claude/skills/verify/SKILL.md` still says to note `git rev-parse origin/factory/phase-1` as the verified base; worktrees share `origin/*` refs, so another lane can move it. Use `git merge-base HEAD origin/factory/phase-1`.

## Acceptance criteria

- [x] The skill records the merge base of `HEAD` and `origin/factory/phase-1` as the verified commit.

## Notes

Only the line naming the verified base in `.claude/skills/verify/SKILL.md` changed; no code is involved.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
