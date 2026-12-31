---
id: BL-3156
title: File a Re-fix task for a finding a re-audit still reproduces
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3143, BL-3155]
touches: [Audit/Tools/New-TasksFromAcceptedFindings.ps1, Audit/Tools/Test-NewTasksFromAcceptedFindings.ps1, Audit/Triage.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3156 — File a Re-fix task for a finding a re-audit still reproduces

## Goal

A fix that did not hold gets a `Re-fix AF-####` task with the re-audit's evidence.

## Context

Model: step 5 of Curl's `Audit/Triage.md` and its script. The re-audit line format is the one
`Write-AuditFindings.ps1` (BL-3155) writes to a finding's `## Re-audits`.

## Acceptance criteria

- [x] An accepted finding with every task Done and a later re-audit that still reproduces it gets one `Re-fix AF-####: <title>` task, added to `tasks`.
- [x] A finding with any open task, or no re-audit dated after its last task, gets nothing.
- [x] `Audit/Triage.md` states the rule.
- [x] The self-test covers both cases and exits 0.

## Notes

- A finding's tasks are its `task`, its `tasks` and every board task titled `Fix`/`Re-fix` naming its ID before the colon; unlisted ones are recorded.
- Only the latest `## Re-audits` line counts, and it must be dated strictly after the last task's `completed` day.
- Self-test passes on Windows PowerShell and pwsh.
- Filed BL-3172: the release workflow's renumber rewrite misses an ID that is not first in `tasks`.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Accepted findings a re-audit still reproduces after their tasks are Done get a Re-fix task
