---
id: BL-3146
title: Export Surl's upstream test-case results as Gaps dashboard data
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3159, BL-3163]
touches: [Gap/Tools/Export-GapDashboardData.ps1, Gap/Tools/Test-ExportGapDashboardData.ps1, Gap/Tools/Fixtures, Gap/README.md, Gap/Gap.shproj, Gap/Gap.projitems, Surl.slnx, CLAUDE.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3146 — Export Surl's upstream test-case results as Gaps dashboard data

## Goal

`Export-GapDashboardData.ps1 -OutputPath <file>` writes ADR-0243's `data.json` from the stated upstream test-case results.

## Context

Source: the "Current" table of `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md` (read it as
`UpstreamTestCasePassRateFile` does). Per platform: `match` = Passed, `gap` = Failed, `excluded` =
test-server-choice, `unmeasured` = Skipped minus test-server-choice. Those rows were measured with the builds
pinned in `UpstreamCurlBuilds.json`; the release comes from that file. No build or curl run is needed. In root
`CLAUDE.md` change only the "Repository layout" tree, adding the `Gap/` line. Model: Curl's
`Gap/Tools/Export-GapDashboardData.ps1`, much reduced.

## Acceptance criteria

- [x] On a fixture table the output equals `Gap/Tools/Fixtures`' expected `data.json`, ignoring `generated`.
- [x] `lowest` is the platform with the smallest match / (match+gap+unmeasured).
- [x] A row whose four counts do not add to its Total, or a `not run` platform, is handled: the first fails the script, the second is listed as not measured, never as zero.
- [x] `history` and `open` are written as empty arrays.
- [x] `Test-ExportGapDashboardData.ps1` exits 0 on Windows PowerShell and `pwsh`.
- [x] `Gap/README.md` states what is measured now and what is not; `dotnet build` of `Surl.slnx` is clean.

## Notes

- Today (pass-rate table): lowest is win-x64, match 1205, gap 0, unmeasured 774, excluded 34 (60.9%). One area, `behaviour`; `protocols` is left out of `areas` until BL-3148 measures it.
- Fixtures: `Gap/Tools/Fixtures/pass-rate.md`, `upstream-curl-builds.json` and `expected-data.json`.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Export-GapDashboardData.ps1 writes ADR-0243's data.json from the pass-rate table; self-test green on powershell and pwsh
