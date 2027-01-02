---
id: BL-3271
title: Put Surl's hooks behind a front door that says which one is off line and why
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/hooks, .claude/settings.json, Documentation/Wiki/New-Computer.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3271 — Put Surl's hooks behind a front door that says which one is off line and why

## Goal

Every Surl hook entry calls a tiny piece that checks the real hook can run, starts it separately, and on any failure or failed feature check says which hook is off line, why, that Claude Code works as normal, and how to update it or turn it off.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rules 1, 2 and 5. Today each hook is called directly; `format-cs.ps1` and `whisper-milestone.ps1` swallow their errors silently, a missing or unparsable script says nothing of its own, and no hook checks that the fields it reads (`tool_input.command`, `tool_input.file_path`, `tool_response`) are there. The Python guard keeps refusing exactly what it refuses now.

## Acceptance criteria

- [x] A test script shows that a hook script that is missing, does not parse or throws produces a message naming the hook, the reason and how to turn it off, and an exit code that does not block the tool call.
- [x] A payload lacking a field a hook reads puts that hook off line with a message instead of doing nothing silently.
- [x] A Claude Code version newer than the tested one that passes the checks keeps working, with a note.
- [x] The Python guard still refuses, through the front door, the command it refuses today when called directly.

## Notes

- 2027-01-01: `.claude/hooks/front-door.ps1` starts each hook as a separate process; `Test-HookFrontDoor.ps1` beside it checks the four criteria (27 checks passed). Each `settings.json` command line was run as written from a checkout root with sample payloads, not inside a live Claude Code session.
- The newest tested Claude Code is `.claude/hooks/tested-claude-code.txt` (2.1.358); BL-3272 can extend it. The running version is read from `AI_AGENT`; without it there is no note.
- Behaviour changes: a payload missing a field, or not JSON, is now reported; a failing `dotnet format` is now reported; the front door stops a hook 5 to 10 seconds before the host's limit; each hook call starts one more PowerShell (about 0.3 s more for the guard).

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Every Surl hook entry calls a front door that reports which hook is off line and why without blocking; the Python guard refuses as before.
