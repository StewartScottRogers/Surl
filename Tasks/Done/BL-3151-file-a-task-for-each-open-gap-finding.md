---
id: BL-3151
title: File a task for each open gap finding
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3150]
touches: [Gap/Tools/New-TasksFromGaps.ps1, Gap/Tools/Test-NewTasksFromGaps.ps1, Gap/Triage.md, Gap/README.md, Gap/Gap.projitems]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3151 — File a task for each open gap finding

## Goal

One command files a `Close GF-####` task for each open gap finding that has none, without asking Stewart.

## Context

Model: Curl's `Gap/Tools/New-TasksFromGaps.ps1` and `Gap/Triage.md`; finding format from
`Gap/Findings/README.md`. It commits and pushes nothing. Claude files these without asking; Stewart may reject any
finding.

## Acceptance criteria

- [x] `-WhatIf` lists the tasks and changes nothing.
- [x] An open finding without an open task gets one `Close GF-####: <title>` task with priority from severity, and records its ID.
- [x] A rejected finding, or one with an open task, gets none; an open finding whose tasks are all Done gets `Re-close GF-####`.
- [x] `Test-NewTasksFromGaps.ps1` covers these on a throwaway board and exits 0.

## Notes

- Added Gap/README.md to touches (the coordinator asked for the run order there). Gap.projitems needs no change: its glob takes the new files.
- Self-test: 16 checks pass under Windows PowerShell and pwsh. -WhatIf on the real findings would file 12 Close tasks (GF-0001 to GF-0012), all Normal, feature. Not run for real.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. New-TasksFromGaps.ps1 files a Close or Re-close task for each open gap finding that needs one; 16 self-test checks pass, not yet run on the real board
