---
id: BL-3147
title: Publish the Gaps dashboard data from gource.yml
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3161, BL-3146]
touches: [.github/workflows/gource.yml]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3147 — Publish the Gaps dashboard data from gource.yml

## Goal

The published Gaps page and tab show Surl's real data.

## Context

Extend BL-3161's `gaps-page` job to run `pwsh Gap/Tools/Export-GapDashboardData.ps1` and commit `gaps/data.json`
beside the page. The sparse checkout needs `Gap`, `Documentation/Conformance` and `UpstreamCurlBuilds.json`. The
`render` job already carries `data.json` over.

## Acceptance criteria

- [x] The job commits `gaps/data.json` only when it differs ignoring `generated`, without force.
- [x] A failing export fails the job and leaves the published `data.json` as it was.
- [x] The header comment says where the data comes from.
- [x] The Notes hold the URL of a `factory/phase-1` run that published it and the lowest score shown, or say it was not yet observed and why.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. gource.yml's gaps-page job now exports and publishes gaps/data.json from factory/phase-1.
