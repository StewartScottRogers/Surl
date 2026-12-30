---
id: BL-3149
title: Run a gap analysis with one script that records a scorecard and the trend history
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3148]
touches: [Gap/RunGapAnalysis.ps1, Gap/Scorecards, Gap/Tools/Export-GapDashboardData.ps1, Gap/Tools/Test-ExportGapDashboardData.ps1, Gap/Tools/Fixtures, Gap/README.md, Gap/Gap.projitems]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3149 — Run a gap analysis with one script that records a scorecard and the trend history

## Goal

`Gap/RunGapAnalysis.ps1` measures this platform, writes a dated scorecard and appends the dashboard's history.

## Context

Model: Curl's `Gap/RunGapAnalysis.ps1` and `Write-GapScorecard.ps1`, without herdr, analysts, workflows or pull
requests. It runs BL-3148's measurement, appends `Gap/Scorecards/history.json`, writes
`Gap/Scorecards/<yyyy-MM-dd_HHmm>.md`, and commits and pushes nothing. Run it once for real and commit its output.

## Acceptance criteria

- [x] One run produces a scorecard with each area and platform's four counts and the lowest score.
- [x] `history.json` gains one entry per platform and stamp; a second run with the same stamp adds none.
- [x] The exporter fills `history` from it, and `-DryRun` changes no file.
- [x] The first real scorecard is committed and the self-test exits 0.

## Notes

- First run: `Gap/Scorecards/2026-12-30_2232.md`, lowest 61.3% (win-x64, behaviour and protocols). `history.json` holds
  one entry per platform with a measured area. `-DryRun` is the runner's; `gource.yml` already checks out `Gap/`.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Gap/RunGapAnalysis.ps1 measures this platform, writes a dated scorecard and appends the dashboard history
