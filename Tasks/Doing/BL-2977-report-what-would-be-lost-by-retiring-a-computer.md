---
id: BL-2977
title: Report what would be lost by retiring a computer
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2976]
touches: [Test-ReadyToRetire.ps1, Documentation/Wiki/New-Computer.md, Surl.slnx]
requirement: none
created: 2026-12-23
completed:
---
# BL-2977 — Report what would be lost by retiring a computer

## Goal

One read-only script says whether anything about Surl exists only on this computer.

## Context

What to look for: uncommitted changes in every worktree; commits on no remote, noting those whose patch is already on `master` (`git cherry`); stashes, noting whether the task each names is Done; tasks in `Doing`; held locks and queue tickets; Claude memory files for this checkout, which are to be read by a person, since only a person can say whether the repository already holds what they say; and `data/`, named but never read (`CLAUDE.md`). It deletes nothing, drops nothing and pushes nothing. On 2026-12-23 the present computer had 6 such commits and 148 stashes; every one that names a task names a finished one, and 9 stashes name none.

## Acceptance criteria

- [ ] The script lists each kind with its count and exits 1 when something needs a decision, 0 when nothing does.
- [ ] It changes nothing: `git status`, `git stash list` and `git for-each-ref` are the same before and after.
- [ ] `New-Computer.md` has a "Retiring a computer" section that uses it.

## Notes

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
