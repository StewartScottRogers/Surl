---
id: BL-3155
title: Write audit findings from the auditors' reports with a script
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3153]
touches: [Audit/Tools/Write-AuditFindings.ps1, Audit/Tools/Test-WriteAuditFindings.ps1, Audit/Scorecards, Audit/Audit.projitems, Audit/Findings/README.md, Audit/README.md, Audit/Triage.md, Audit/Instructions/Report-Format.md, Tasks/Backlog]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3155 — Write audit findings from the auditors' reports with a script

## Goal

One command turns the auditors' report blocks into `proposed` findings, re-audit results and a scorecard.

## Context

Copy and reduce Curl's `Audit/Tools/Write-AuditFindings.ps1` and `Write-AuditScorecard.ps1` to about 300 lines.
Formats: `Audit/Instructions/Report-Format.md` and `Audit/Findings/README.md`. It writes into a checkout of the
`audit` branch given by parameter and commits and pushes nothing. An accepted finding closes only when its auditor's
re-audit says it no longer reproduces (ADR-0243); a task reaching Done never closes it.

## Acceptance criteria

- [x] A new finding key gets the next `AF` number as `status: proposed`; a repeated key writes no second file.
- [x] A re-audit "does not reproduce" closes an accepted finding and logs it; "reproduces" logs it and leaves it accepted.
- [x] A malformed report block fails with a non-zero exit and writes nothing.
- [x] A scorecard with each auditor's counts is written under `Audit/Scorecards` of the target checkout.
- [x] `Test-WriteAuditFindings.ps1` covers these and exits 0.

## Notes

- `Audit/Scorecards` holds nothing on `factory/phase-1`: scorecards are on `audit` only (ADR-0243). `Audit.projitems` takes files by glob.
- Re-audit lines go to `## Re-audits`; `## Log` holds status moves only. BL-3156's context said otherwise and was corrected.
- touches widened to the four documents that called the script or auditors not built.
- Self-test passes under Windows PowerShell and pwsh.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Write-AuditFindings.ps1 turns the auditors' reports into proposed findings, re-audit results and a scorecard
