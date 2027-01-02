---
id: BL-3266
title: Bring Surl's hooks and surl-mcp up to the compatibility standard
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [.claude/hooks, .claude/settings.json, Application/Surl.Mcp, Application/Surl.Mcp.UnitLibrary]
requirement: none
created: 2027-01-01
completed:
---
# BL-3266 — Bring Surl's hooks and surl-mcp up to the compatibility standard

## Goal

Surl's four Claude Code hooks and `surl-mcp` meet `Standards/Compatibility.md` of ohreallymedia (commit 4c9629c), or each unmet rule has its own task.

## Context

Stewart approved the standard on 2027-01-01: "approve the compatibility standard". It applies to hooks and MCP servers. In scope here: `.claude/hooks/` (`update-checkout.ps1`, `refuse-python.ps1`, `format-cs.ps1`, `whisper-milestone.ps1`), their entries in `.claude/settings.json`, and `surl-mcp`.

The start scripts are not in scope: holding back host updates is to be built once and shared. The shared test kit is AgentJig.Claude's to build.

Nothing has been checked against the standard yet. Seen in `.claude/settings.json`: two hooks have a time limit and two (`refuse-python.ps1`, `format-cs.ps1`) have none (rule 3). `refuse-python.ps1` is a guard (rule 5).

## Acceptance criteria

- [ ] The Notes hold one line per hook and for `surl-mcp`, saying for each of the standard's rules 1 to 6 whether it is met, unmet or does not apply, with the evidence.
- [ ] Every hook entry in `.claude/settings.json` has a time limit.
- [ ] Each rule left unmet has a task on the board, named in the Notes.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- 2027-01-01, ohreallymedia broadcast 20270101T191722Z: point 3 of the standard now names the off switch, `%LOCALAPPDATA%\darkfactory\tools-off` (without LOCALAPPDATA, `~/.local/share/darkfactory/tools-off`). Every tool reads it, so check against a later commit of the standard than 4c9629c.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
