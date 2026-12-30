---
id: BL-3144
title: Release accepted audit findings as tasks from a GitHub Actions workflow
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3143]
touches: [.github/workflows/release-approved-findings.yml]
requirement: none
created: 2026-12-30
completed:
---
# BL-3144 — Release accepted audit findings as tasks from a GitHub Actions workflow

## Goal

A `workflow_dispatch` run files the accepted findings' tasks on `factory/phase-1` and records them on `audit`.

## Context

Copy Curl's `.github/workflows/release-approved-findings.yml`, with `factory/phase-1` for `work/dark-factory`,
BL-3143's script and its parameters, and without the pull request step (ADR-0243: `audit` is never merged). No
force push. Check out the action version Surl's other workflows use. GitHub dispatches only a workflow present on
`master`, so it works from the page once the coordinator's usual merge carries it there. A push made with
`GITHUB_TOKEN` starts no other workflow.

## Acceptance criteria

- [ ] Input `findings` accepts comma-separated `AF-####` IDs or empty, and refuses anything else before any change.
- [ ] A `-WhatIf` preview is written to the job summary before filing.
- [ ] New task files are rebased on `factory/phase-1`, run through `task-board.ps1 dedupe` and pushed, with three tries.
- [ ] The findings' `task` lines, with renumbered IDs rewritten, are then pushed to `audit`; if the task push failed, no finding changes.
- [ ] With nothing to release the run succeeds and pushes nothing; the YAML parses.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
