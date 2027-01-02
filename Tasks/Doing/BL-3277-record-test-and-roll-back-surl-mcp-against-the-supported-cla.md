---
id: BL-3277
title: Record, test and roll back surl-mcp against the supported Claude Code releases
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3276]
touches: [Application/Surl.Mcp, .claude/hooks, .github/workflows/mcp-compatibility.yml, .github/workflows/hook-compatibility.yml]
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

- [x] `Application/Surl.Mcp/README.md` names the Claude Code releases tested and the one command that goes back to the previous `surl-mcp`.
- [ ] A workflow runs the fault tests on those releases and daily on the newest.
- [ ] A new Claude Code release creates or reports a task.

## Notes

- `Application/Surl.Mcp/Test-SurlMcpInClaudeCode.ps1` runs a real Claude Code with this checkout's `surl-mcp` (non-AOT
  publish) and puts each fault into the front door's child with a .NET startup hook. The model stand-in moved to
  `.claude/hooks/ClaudeCodeStandInModel.ps1`, used by the hooks test too; release picking to
  `Select-ClaudeCodeReleases.ps1`, used by both workflows. The hooks tests passed again on 2.1.358.
- Box 1: rollback seen with `--tool-path` on a temporary folder: 1.0.1 to 1.0.0 refuses without `--allow-downgrade`
  (exit 1), and with it `surl-mcp --version` then answers 1.0.0. Neither has the front door. No global install.
- Found: a hung server ties Claude Code's 30 s connect timeout, so the explanation is lost. Filed BL-3283.

## Log

- 2027-01-01: Created.
- 2027-01-02: Backlog -> Doing.
