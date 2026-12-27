---
id: BL-3035
title: Fail a workflow when a library drops below its coverage gates
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/coverage-gate.yml, Documentation/Planning/Decisions/ADR-0233-a-workflow-that-fails-on-a-coverage-gap.md, Documentation/Planning/Decisions/README.md]
requirement: NFR-002
created: 2026-12-26
completed:
---
# BL-3035 — Fail a workflow when a library drops below its coverage gates

## Goal

A gap in line coverage, branch coverage or CRAP score turns a workflow red without anyone running a script by hand.

## Context

NFR-002, NFR-003 and NFR-005 are `Draft`: `Measure-CodeQuality.ps1` exits 1 on a gap, but `gource.yml` ignores that exit code and nothing else runs it. `master` is protected: do not rename or change a job of `ci.yml`, and do not make the new job a required check, which is Stewart's decision.

## Acceptance criteria

- [ ] `coverage-gate.yml` runs `Measure-CodeQuality.ps1` on Windows for a pull request to `master` and by hand, fails when the script does, and lists the gaps in its summary.
- [ ] It splits the libraries over parallel jobs, every library measured exactly once (checked by the workflow itself), and the slowest job stays under 30 minutes.
- [ ] One run on a branch is green or names real gaps; each real gap is filed as a task. The run is named in the Notes.
- [ ] One run with a deliberate gap on a temporary branch that is never merged is red. The run is named in the Notes.
- [ ] ADR-0233 records the decision, including that the job is not a required check.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
