---
id: BL-3150
title: Write a gap finding for each cause of a measured gap
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3149]
touches: [Gap/Tools/Write-GapFindings.ps1, Gap/Tools/Test-WriteGapFindings.ps1, Gap/Findings, Gap/Tools/Fixtures, Gap/Tools/Export-GapDashboardData.ps1, Gap/Tools/Test-ExportGapDashboardData.ps1, Gap/README.md, Gap/Gap.projitems]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3150 — Write a gap finding for each cause of a measured gap

## Goal

Measured `gap` and `unmeasured` items are recorded as `GF-####` findings that the dashboard lists.

## Context

Model: Curl's `Gap/Tools/Write-GapFindings.ps1` and `Gap/Findings/README.md`. Input: the measurements and, when
present, the analysts' report blocks (grouping by cause); without reports, one finding per area and reason.
Upstream test-case skip reasons come from the second table of `Upstream-Test-Case-Pass-Rate.md`. A finding closes
only when a later measurement shows every item `match` or `excluded` with a reason, never because a task is Done.

## Acceptance criteria

- [x] `Gap/Findings/README.md` and `FINDING-TEMPLATE.md` state the format, statuses and closing rule.
- [x] A new cause gets the next `GF` number; a second run over the same measurement writes nothing new.
- [x] A finding whose items all match is closed, and one that fails again reopens with `regression: true`.
- [x] The exporter fills `open` from the open findings.
- [x] `Test-WriteGapFindings.ps1` covers these and exits 0.

## Notes

- `Write-GapFindings.ps1`: `behaviour` items are the skip reasons (and `failed`); a report block is an input by `-ReportPath`.
- First real run filed GF-0001 to GF-0012, all `behaviour`; `protocols` has no gap. No finding for `test-server-choice`.
- The `osx-arm64` column of the pass-rate file's skip table adds to 697, its `Current` row says 677 skipped: the column is older. The script warns.
- `RunGapAnalysis.ps1` does not call the writer (outside `touches`).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Write-GapFindings.ps1 files, closes and reopens one gap finding per cause, and the dashboard lists the open ones
