---
id: BL-3277
title: Record, test and roll back surl-mcp against the supported Claude Code releases
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3276]
touches: [Application/Surl.Mcp/README.md, .github/workflows/mcp-compatibility.yml]
requirement: none
created: 2027-01-01
completed:
---
# BL-3277 — Record, test and roll back surl-mcp against the supported Claude Code releases

## Goal

Each `surl-mcp` release records the Claude Code releases it was tested on, is tested on the current one and the two before it and daily on the newest, and has a one-command rollback.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rules 4 and 6. `surl-mcp` saves no settings of its own. Its README names `--version` for installing a given version but no tested Claude Code releases.

## Acceptance criteria

- [ ] `Application/Surl.Mcp/README.md` names the Claude Code releases tested and the one command that goes back to the previous `surl-mcp`.
- [ ] A workflow runs the fault tests on those releases and daily on the newest.
- [ ] A new Claude Code release creates or reports a task.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-02: Backlog -> Doing.
