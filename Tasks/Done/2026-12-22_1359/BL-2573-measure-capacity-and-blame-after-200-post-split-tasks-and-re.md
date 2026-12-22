---
id: BL-2573
title: Measure capacity and blame after 200 post-split tasks and record whether the split paid
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Project-Split-Plan.md, Documentation/Planning/Decisions/ADR-0206-composition-stores-cli-help-and-the-conformance-runners-get-their-own-projects.md]
requirement: none
created: 2026-12-10
completed: 2026-12-17
---
# BL-2573 — Measure capacity and blame after 200 post-split tasks and record whether the split paid

## Goal

ADR-0206 records whether the project split raised capacity, measured on about 200 tasks filed after it.

## Context

BL-2564 (D1) could not measure the split's effect: only 5 tasks had been filed after C0, and past tasks keep their old `touches`. The plan predicted 8.06 tasks a wave against 6.94 before (Documentation/Planning/Project-Split-Plan.md sections 4, 5a and 5a-D1; ADR-0206 Log). Wait until about 200 tasks numbered BL-2573 or later exist, then run `Measure-IntegrationThroughput.ps1 -SimulateFrom 2573` (and its blame list of the paths that block most), plus the landing, claim-to-done and lock-hold figures.

## Acceptance criteria

- [x] At least 150 tasks numbered BL-2573 or later exist when this runs (otherwise it stays in Backlog).
- [x] ADR-0206 gains a dated amendment with the simulated tasks per wave, the top blocking paths, and the landing, claim-to-done and lock-hold figures, compared with M1 and D1, saying whether the split paid.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Needs about 150-200 tasks numbered BL-2573 or later before the measurement means anything; bring it back then
- 2026-12-17: Deferred -> Backlog. 343 tasks numbered BL-2573 or later are Done; the measurement can be taken (Stewart, 2026-12-17)
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. Measured 8.39 tasks a wave on 344 post-split tasks (5.55 before); ADR-0206 amendment records the verdict
