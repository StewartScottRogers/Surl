---
id: BL-3272
title: Record what Surl's hooks were tested on and give a one-command way back
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/hooks, Documentation/Wiki/New-Computer.md]
requirement: none
created: 2027-01-01
completed:
---
# BL-3272 — Record what Surl's hooks were tested on and give a one-command way back

## Goal

Each Surl hook release records the Claude Code versions it was tested on, and one command returns the hooks to the previous release.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rule 4. Nothing records this today. The hooks save no settings, so the versioned-settings part does not apply unless BL-3274 saves a failure count, which then carries a version number.

## Acceptance criteria

- [ ] A committed file names the Claude Code versions the current hooks were tested on, the current release and the two before it.
- [ ] `Documentation/Wiki/New-Computer.md` states the one command that goes back to the previous hook release, and that command was run in a throwaway worktree.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
