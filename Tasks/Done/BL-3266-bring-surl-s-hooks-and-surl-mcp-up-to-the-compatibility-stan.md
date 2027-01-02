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
completed: 2027-01-01
---
# BL-3266 — Bring Surl's hooks and surl-mcp up to the compatibility standard

## Goal

Surl's four Claude Code hooks and `surl-mcp` meet `Standards/Compatibility.md` of ohreallymedia (commit 4c9629c), or each unmet rule has its own task.

## Context

Stewart approved the standard on 2027-01-01: "approve the compatibility standard". It applies to hooks and MCP servers. In scope here: `.claude/hooks/` (`update-checkout.ps1`, `refuse-python.ps1`, `format-cs.ps1`, `whisper-milestone.ps1`), their entries in `.claude/settings.json`, and `surl-mcp`.

The start scripts are not in scope: holding back host updates is to be built once and shared. The shared test kit is AgentJig.Claude's to build.

Nothing has been checked against the standard yet. Seen in `.claude/settings.json`: two hooks have a time limit and two (`refuse-python.ps1`, `format-cs.ps1`) have none (rule 3). `refuse-python.ps1` is a guard (rule 5).

## Acceptance criteria

- [x] The Notes hold one line per hook and for `surl-mcp`, saying for each of the standard's rules 1 to 6 whether it is met, unmet or does not apply, with the evidence.
- [x] Every hook entry in `.claude/settings.json` has a time limit.
- [x] Each rule left unmet has a task on the board, named in the Notes.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- 2027-01-01, ohreallymedia broadcast 20270101T191722Z: point 3 of the standard now names the off switch, `%LOCALAPPDATA%\darkfactory\tools-off` (without LOCALAPPDATA, `~/.local/share/darkfactory/tools-off`). Every tool reads it, so check against a later commit of the standard than 4c9629c.
- 2027-01-01, checked against the standard as it is on ohreallymedia's default branch that day. Rules are the standard's 1 front door, 2 feature tests, 3 no loops (time limit, no self-restart, off after three failures, off switch), 4 releases, 5 guards and helpers, 6 proved before release.
- `update-checkout.ps1`: 1 unmet, called directly; it reports its own errors, but not a script that cannot run (BL-3271). 2 unmet, no feature check (BL-3271). 3 unmet in part: met for the limit (240 s, and each git call has its own), no self-restart and the off switch (added here); no three-failure stop (BL-3274). 4 unmet, no tested-on record or rollback command; saves no settings (BL-3272). 5 met: a helper; every failure and the off switch print "Checkout NOT updated" and why. 6 unmet, no tests (BL-3275).
- `refuse-python.ps1`: 1 unmet, called directly; it now reports its own errors (BL-3271). 2 unmet, a payload without `tool_input.command` passes silently (BL-3271). 3 unmet in part: met for the limit (30 s, added here), no self-restart and the off switch (added here); no three-failure stop (BL-3274). 4 unmet (BL-3272). 5 unmet in part: says why, the off switch is the user's override and it says when it is off or off line; but it also refuses some text that only mentions Python (BL-3278). 6 unmet (BL-3275).
- `format-cs.ps1`: 1 unmet, called directly and swallows errors (BL-3271). 2 unmet (BL-3271). 3 unmet in part: met for the limit (120 s, added here), no self-restart and the off switch (added here); no three-failure stop (BL-3274). 4 unmet (BL-3272). 5 unmet in part: says so when switched off, silent when it fails (BL-3271). 6 unmet (BL-3275).
- `whisper-milestone.ps1`: 1 unmet, called directly and swallows errors (BL-3271). 2 unmet (BL-3271). 3 unmet in part: met for the limit (180 s), no self-restart and the off switch (added here); no three-failure stop (BL-3274). 4 unmet (BL-3272). 5 unmet in part: says so when switched off, silent when it fails (BL-3271); `~/.claude/whisper.off` stays silent as before. 6 unmet (BL-3275).
- `surl-mcp`: 1 unmet, the host starts it directly (BL-3276). 2 unmet in part: it negotiates the MCP protocol revision (`McpProtocolVersions`), with no note and no off-line on a failed check (BL-3276). 3 unmet: only `wait_for_event` has a limit (60 s), no off switch (BL-3273), no three-failure stop (BL-3276); it does not restart itself. 4 unmet, the README names `--version` but no tested Claude Code releases; saves no settings (BL-3277). 5 unmet in part: a helper; a failed tool call answers an error and the session carries on, but off line it says nothing (BL-3273, BL-3276). 6 unmet, `Surl.Mcp.UnitTests` run against no Claude Code release and inject no host fault (BL-3277).
- The off switch was checked with `LOCALAPPDATA` pointed at a temporary folder in a child process; the real file was never touched.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Surl's four hooks honour the tools-off switch and have time limits; each unmet compatibility rule has a task (BL-3271 to BL-3278).
