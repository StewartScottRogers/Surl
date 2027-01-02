---
id: BL-3284
title: Refuse the forms of running Python that the guard lets through today
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/hooks]
requirement: none
created: 2027-01-02
completed:
---
# BL-3284 — Refuse the forms of running Python that the guard lets through today

## Goal

`.claude/hooks/refuse-python.ps1` refuses the forms of running the interpreter that it lets through today.

## Context

Found by BL-3278 on 2027-01-02 and left unchanged because changing refusals was out of its scope. The old pattern lets these run the interpreter: `pwsh -Command` with the interpreter straight after the opening quote; dot-sourcing it; `then` or `do` followed by it and `;` with no space; and the interpreter straight before a closing quote after `&`. Extend `.claude/hooks/Test-RefusePython.ps1`.

## Acceptance criteria

- [ ] `Test-RefusePython.ps1` shows each of the four forms exits 2.
- [ ] Every command that script shows as passing today still exits 0.

## Notes

Changing what a guard refuses only tightens it here; nothing that runs no interpreter should start being refused.

## Log

- 2027-01-02: Created.
