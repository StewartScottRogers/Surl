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
completed:
---
# BL-3156 — File a Re-fix task for a finding a re-audit still reproduces

## Goal

A fix that did not hold gets a `Re-fix AF-####` task with the re-audit's evidence.

## Context

Model: step 5 of Curl's `Audit/Triage.md` and its script. The re-audit line format is the one
`Write-AuditFindings.ps1` (BL-3155) writes to a finding's `## Re-audits`.

## Acceptance criteria

- [ ] An accepted finding with every task Done and a later re-audit that still reproduces it gets one `Re-fix AF-####: <title>` task, added to `tasks`.
- [ ] A finding with any open task, or no re-audit dated after its last task, gets nothing.
- [ ] `Audit/Triage.md` states the rule.
- [ ] The self-test covers both cases and exits 0.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
