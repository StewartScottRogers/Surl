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
completed: 2027-01-01
---
# BL-3272 — Record what Surl's hooks were tested on and give a one-command way back

## Goal

Each Surl hook release records the Claude Code versions it was tested on, and one command returns the hooks to the previous release.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rule 4. Nothing records this today. The hooks save no settings, so the versioned-settings part does not apply unless BL-3274 saves a failure count, which then carries a version number.

## Acceptance criteria

- [x] A committed file names the Claude Code versions the current hooks were tested on, the current release and the two before it.
- [x] `Documentation/Wiki/New-Computer.md` states the one command that goes back to the previous hook release, and that command was run in a throwaway worktree.

## Notes

- 2027-01-01: The record is `.claude/hooks/tested-claude-code.txt`. Only 2.1.358 is installed on the testing computer and none was downloaded, so the two releases before it are recorded as not tested. Testing them is BL-3275.
- `Test-HookFrontDoor.ps1`: 27 passed. It runs the scripts directly, not inside a live Claude Code session.
- The way back, `git restore --overlay --source=969a22d9e -- .claude/hooks .claude/settings.json`, was run in a throwaway worktree: HEAD unchanged, five files modified and equal to 969a22d9e, none deleted, settings.json parsed, the restored scripts answered sample payloads, and `git restore --source=HEAD` undid it.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. The hooks record the Claude Code release they were tested on, and one git restore command returns them to the previous hook release.
