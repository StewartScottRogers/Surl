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
completed: 2026-12-23
---
# BL-2977 — Report what would be lost by retiring a computer

## Goal

One read-only script says whether anything about Surl exists only on this computer.

## Context

What to look for: uncommitted changes in every worktree; commits on no remote, noting those whose patch is already on `master` (`git cherry`); stashes, noting whether the task each names is Done; tasks in `Doing`; held locks and queue tickets; Claude memory files for this checkout, which are to be read by a person, since only a person can say whether the repository already holds what they say; and `data/`, named but never read (`CLAUDE.md`). It deletes nothing, drops nothing and pushes nothing. On 2026-12-23 the present computer had 6 such commits and 148 stashes; every one that names a task names a finished one, and 9 stashes name none.

## Acceptance criteria

- [x] The script lists each kind with its count and exits 1 when something needs a decision, 0 when nothing does.
- [x] It changes nothing: `git status`, `git stash list` and `git for-each-ref` are the same before and after.
- [x] `New-Computer.md` has a "Retiring a computer" section that uses it.

## Notes

- `Test-ReadyToRetire.ps1` asks origin with `git ls-remote`, which writes nothing, so no answer rests on old tracking refs. Every item of every kind counts towards exit 1; finished worktrees and `<checkout>.logs` do not.
- Proved in temporary repositories with a space in their path, in Windows PowerShell 5.1 and PowerShell 7: every file under them, git's own included, was byte for byte the same after each run. About 8 s with 345 branches, 148 stashes and 17 worktrees.
- Not run against the real checkout by the subagent: its worktree isolation refuses git commands in the main checkout, and the script runs git there. The coordinator runs it.

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. Test-ReadyToRetire.ps1 reports what exists only on this computer, and New-Computer.md says how to retire one.
