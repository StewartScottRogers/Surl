---
id: BL-3278
title: Let the Python guard pass text that only mentions Python, such as a word after a backtick in a quoted string
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/hooks/refuse-python.ps1]
requirement: none
created: 2027-01-01
completed: 2027-01-02
---
# BL-3278 — Let the Python guard pass text that only mentions Python, such as a word after a backtick in a quoted string

## Goal

`refuse-python.ps1` refuses a command only when it would run Python, not when a quoted string or here-string merely mentions it.

## Context

Rule 5 of `Standards/Compatibility.md` (ohreallymedia): a guard blocks only the risky action it protects. Found by BL-3266 on 2027-01-01: a PowerShell command that wrote task text, with the interpreter's name straight after a Markdown backtick inside a here-string, was refused although it ran no Python. The pattern counts a backtick, `(`, `;`, `&` and `|` as the start of a command even inside quoted text.

## Acceptance criteria

- [x] A test script shows that a command whose only mention of Python is inside a PowerShell here-string or quoted string, after a backtick, `;` or `|`, exits 0.
- [x] The same script shows that every form refused today that does run Python, including bash backtick substitution and `bash -c`, still exits 2.

## Notes

- `.claude/hooks/Test-RefusePython.ps1` is the test script. Its refusal cases were run against the old guard first, and all were refused by it.
- The old pattern still decides what may be refused, so nothing new is refused. A match is let through only for `tool_name` PowerShell,
  when the parsed command holds only literals, plain variables, assignments and pipelines, and each command is `Write-Output`,
  `Write-Host`, `Select-String`, `Set-Content`, `Add-Content`, `Out-File`, `git add` or `git commit`, with listed parameters only.
- Still refused though harmless: any mention in Bash; a mention beside any other command (`git log --grep`, `powershell -File ... -Reason`);
  a write to a path held in a variable; a file write and `git` in one command; `$(...)` or a method call anywhere in the command.
- Found, not changed (refusals are out of scope): the old pattern does not refuse `pwsh -Command "<interpreter> -V"`, `. <interpreter>`,
  `then <interpreter>;` with no space before the `;`, or an interpreter right before a closing quote after `;` or `&`.
- The way back in `Documentation/Wiki/New-Computer.md` still holds: it restores `refuse-python.ps1` from `740815150`; no setting or front door changed.

## Log

- 2027-01-01: Created.
- 2027-01-02: Backlog -> Doing.
- 2027-01-02: Doing -> Done. The Python guard passes PowerShell that only mentions the interpreter in text, and refuses as before otherwise
