---
id: BL-3275
title: Test Surl's hooks with injected faults on the supported Claude Code releases
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3271]
touches: [.claude/hooks, .github/workflows/hook-compatibility.yml]
requirement: none
created: 2027-01-01
completed:
---
# BL-3275 — Test Surl's hooks with injected faults on the supported Claude Code releases

## Goal

Surl's hooks are tested with injected faults on the supported Claude Code releases before a change lands, and daily on the newest.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rule 6. No hook has a test today. The shared test kit is AgentJig.Claude's to build; use it if it exists when this task is claimed. A new Claude Code release creates a task.

## Acceptance criteria

- [ ] Tests inject a missing feature, a garbage reply, a hang and a crash, and show Claude Code still starts and the tool call carries on.
- [ ] A workflow runs them on the current Claude Code release and the two before it on a pull request, and daily on the newest.
- [ ] The workflow files or reports a task when a new Claude Code release appears.

## Notes

- 2027-01-01: AgentJig.Claude has the shared kit (`compat/kit.js`). It drives only Node hooks behind its own `door.js`, so
  it cannot test Surl's PowerShell hooks; not used. Its signed-out run shows only that a session starts.
- `Test-HooksInClaudeCode.ps1` runs a real Claude Code against a stand-in for the model on loopback
  (`ANTHROPIC_BASE_URL`, a made-up token, temporary home and settings), so tool calls and their hooks run with no
  sign-in, key or cost. `hang` shortens the front door's `-Seconds` to 8 in the copied settings.
- A new release is reported as a GitHub issue (`issues: write` on that one job). The daily schedule and
  `workflow_dispatch` need the workflow on master; no release newer than 2.1.358 existed, so no issue has been filed.
## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
