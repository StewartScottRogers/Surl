---
id: BL-3233
title: Measure the protocols gap on every platform in a dispatched CI job
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/ci.yml, Gap/Measurements/protocols.json, Gap/Scorecards, Gap/README.md]
requirement: none
created: 2027-01-01
completed:
---
# BL-3233 — Measure the protocols gap on every platform in a dispatched CI job

## Goal

`Gap/Measurements/protocols.json` holds a measurement for all six platforms.

## Context

The gap scorecard `Gap/Scorecards/2027-01-01_0428.md` shows `protocols` measured on win-x64 only; `Gap/Tools/Measure-SchemeGap.ps1` measures the platform it runs on, so the other five need CI runners. A workflow that exists only on a branch cannot be dispatched, so add the job to `ci.yml`, run only on `workflow_dispatch`, and dispatch it with `.claude/skills/task-board/dispatch-workflow.ps1`. All sessions share one GitHub API limit: ask about a run no more than once every 10 minutes.

## Acceptance criteria

- [ ] A dispatched run measures the schemes on all six platforms and uploads each result.
- [ ] `Gap/Measurements/protocols.json` has an entry for each of the six platforms, with the commit and date measured.
- [ ] A scorecard from `Gap/RunGapAnalysis.ps1 -SkipMeasurement` shows no `protocols` row as not measured.

## Notes

- `ci.yml` has the input `protocols_gap` and the job `protocols-gap` (six legs, every other job skipped, its own
  concurrency group). Its two commands were run on win-x64 before landing: all schemes matched or excluded.
- When the run completes: `gh run download <id> -D <new empty folder>`, copy the platform entry of each
  `protocols-gap-<platform>` artifact's `protocols.json` into `Gap/Measurements/protocols.json` (all six, win-x64
  too, so they share one commit), keeping the file's format (two-space `ConvertTo-Json`, LF, no BOM), then run
  `pwsh -NoProfile -File Gap/RunGapAnalysis.ps1 -SkipMeasurement` and commit the scorecard and `history.json`.
  A `gap` or `unmeasured` item goes to the gap office, not into this task.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
