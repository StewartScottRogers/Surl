---
id: BL-3168
title: Say in Gap/README.md that gource.yml publishes the gap data
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-3147]
touches: [Gap/README.md]
requirement: none
created: 2026-12-30
completed:
---
# BL-3168 — Say in Gap/README.md that gource.yml publishes the gap data

## Goal

`Gap/README.md` states truly which workflow publishes the gap dashboard's data.

## Context

Its "Not yet built" section says "No workflow publishes the data". Since BL-3147 the `gaps-page` job of
`.github/workflows/gource.yml` runs `Gap/Tools/Export-GapDashboardData.ps1` on `factory/phase-1` and publishes
`gaps/data.json` on the `gource` branch (ADR-0243). BL-3147's `touches` did not name `Gap/`.

## Acceptance criteria

- [ ] `Gap/README.md` no longer says that no workflow publishes the data, and says that the `gaps-page` job does.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
