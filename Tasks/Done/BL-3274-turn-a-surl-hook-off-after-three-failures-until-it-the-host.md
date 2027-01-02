---
id: BL-3274
title: Turn a Surl hook off after three failures until it, the host or a reset changes that
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3271]
touches: [.claude/hooks, .claude/settings.json]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3274 — Turn a Surl hook off after three failures until it, the host or a reset changes that

## Goal

A Surl hook that fails three times turns itself off, says so, and stays off until the hook, Claude Code or a reset changes that.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rule 3. The tools-off file and time limits are already in place (BL-3266); no hook counts failures today. The Python guard, once off, says so and refuses nothing.

## Acceptance criteria

- [x] A test shows the fourth call of a failing hook does not run it and says it is off and how to reset it.
- [x] A changed hook file or Claude Code version, or the documented reset, turns it on again.
- [x] The saved failure state carries a version number and lives outside the repository.

## Notes

- 2027-01-01: `front-door.ps1` counts failures in a row in `darkfactory\surl-hook-failures\<Hook>-<fingerprint>.json` under `%LOCALAPPDATA%` (`{"version":1,"failures":n}`). The fingerprint is the front door, the hook script and the Claude Code release. A success deletes the file. A file that cannot be read or saved counts as none, so the hook runs. The reset is deleting the file the message names (`Documentation/Wiki/New-Computer.md`).
- A hook that says itself "<Hook> is off line" and exits 0 (`refuse-python`, `update-checkout`) is counted too. `.claude/settings.json` is unchanged.
- `Test-HookFrontDoor.ps1`: 47 passed on Windows with Claude Code 2.1.358; not run inside a live session. The way back is now `git restore --overlay --source=740815150 ...`, run in a throwaway worktree.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. A Surl hook that fails three times in a row is not run again, and says so, until it, Claude Code or a reset changes that.
