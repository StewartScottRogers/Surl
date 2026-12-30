---
id: BL-3143
title: File a task for each accepted audit finding with a script
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3163]
touches: [Audit/Tools/New-TasksFromAcceptedFindings.ps1, Audit/Tools/Test-NewTasksFromAcceptedFindings.ps1, Audit/Triage.md, Audit/Audit.projitems, Audit/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3143 — File a task for each accepted audit finding with a script

## Goal

One command turns every `accepted` finding without a task into a board task and records the ID in the finding.

## Context

Copy and trim Curl's `Audit/Tools/New-TasksFromAcceptedFindings.ps1` and `Audit/Triage.md`. Findings are read from
a checkout of the `audit` branch (`-FindingsFolder`); tasks are filed with `task-board.ps1` in the board checkout
(`-BoardRoot`, no fixed machine path). Severity maps to priority and auditor to pipeline as Curl's `Triage.md`
table says; leave Curl's `lane: no` and re-fix rules out (re-fix is BL-3156). The script commits and pushes nothing.
The self-test works on a throwaway board and findings folder, on Windows PowerShell and `pwsh`.

## Acceptance criteria

- [x] `-WhatIf` lists what would be filed and changes no file.
- [x] An `accepted` finding with `task: none` gets one task titled `Fix AF-####: <title>` and its `task` and `tasks` fields set.
- [x] A finding in any other status, or that already has a task, gets nothing.
- [x] `-Id AF-0001,AF-0002` limits the run to those; a malformed ID stops it with a non-zero exit and no change.
- [x] `Test-NewTasksFromAcceptedFindings.ps1` covers these cases and exits 0.

## Notes

- `Audit/Audit.projitems` needed no edit: its single wildcard already takes `Audit/Tools/` and `Audit/Triage.md`.
- `Audit/README.md` added to `touches`: it listed the script and triage as not built.
- `tasks` is set to the one new ID, as the second acceptance box asks; `Audit/Findings/README.md` and ADR-0243 say
  it may be left empty when `task` names the only one.
- A board task already titled `Fix AF-####:` is recorded in the finding instead of filing a second one.
- Self-test: 17 checks pass under Windows PowerShell and `pwsh` on Windows.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. One command files a task for each accepted audit finding and records its ID in the finding; self-test passes on Windows PowerShell and pwsh.
