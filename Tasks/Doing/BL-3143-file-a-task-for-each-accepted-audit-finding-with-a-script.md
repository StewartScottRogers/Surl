---
id: BL-3143
title: File a task for each accepted audit finding with a script
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3163]
touches: [Audit/Tools/New-TasksFromAcceptedFindings.ps1, Audit/Tools/Test-NewTasksFromAcceptedFindings.ps1, Audit/Triage.md, Audit/Audit.projitems]
requirement: none
created: 2026-12-30
completed:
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

- [ ] `-WhatIf` lists what would be filed and changes no file.
- [ ] An `accepted` finding with `task: none` gets one task titled `Fix AF-####: <title>` and its `task` and `tasks` fields set.
- [ ] A finding in any other status, or that already has a task, gets nothing.
- [ ] `-Id AF-0001,AF-0002` limits the run to those; a malformed ID stops it with a non-zero exit and no change.
- [ ] `Test-NewTasksFromAcceptedFindings.ps1` covers these cases and exits 0.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
