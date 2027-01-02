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
completed:
---
# BL-3278 — Let the Python guard pass text that only mentions Python, such as a word after a backtick in a quoted string

## Goal

`refuse-python.ps1` refuses a command only when it would run Python, not when a quoted string or here-string merely mentions it.

## Context

Rule 5 of `Standards/Compatibility.md` (ohreallymedia): a guard blocks only the risky action it protects. Found by BL-3266 on 2027-01-01: a PowerShell command that wrote task text, with the interpreter's name straight after a Markdown backtick inside a here-string, was refused although it ran no Python. The pattern counts a backtick, `(`, `;`, `&` and `|` as the start of a command even inside quoted text.

## Acceptance criteria

- [ ] A test script shows that a command whose only mention of Python is inside a PowerShell here-string or quoted string, after a backtick, `;` or `|`, exits 0.
- [ ] The same script shows that every form refused today that does run Python, including bash backtick substitution and `bash -c`, still exits 2.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-02: Backlog -> Doing.
