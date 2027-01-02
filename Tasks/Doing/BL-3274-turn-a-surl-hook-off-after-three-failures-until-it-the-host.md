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
completed:
---
# BL-3274 — Turn a Surl hook off after three failures until it, the host or a reset changes that

## Goal

A Surl hook that fails three times turns itself off, says so, and stays off until the hook, Claude Code or a reset changes that.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rule 3. The tools-off file and time limits are already in place (BL-3266); no hook counts failures today. The Python guard, once off, says so and refuses nothing.

## Acceptance criteria

- [ ] A test shows the fourth call of a failing hook does not run it and says it is off and how to reset it.
- [ ] A changed hook file or Claude Code version, or the documented reset, turns it on again.
- [ ] The saved failure state carries a version number and lives outside the repository.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
