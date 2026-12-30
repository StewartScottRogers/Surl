---
id: BL-3172
title: Rewrite a renumbered Re-fix task ID in its finding's tasks list when releasing audit findings
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release-approved-findings.yml]
requirement: none
created: 2026-12-30
completed:
---
# BL-3172 — Rewrite a renumbered Re-fix task ID in its finding's tasks list when releasing audit findings

## Goal

A Re-fix task that `task-board.ps1 dedupe` renumbers during a release leaves its new ID in both the finding's `task` and `tasks` lines.

## Context

`.github/workflows/release-approved-findings.yml` rewrites a renumbered ID with a pattern that matches it only
when it comes first after `task:` or `tasks:`. Since BL-3156 the script
(`Audit/Tools/New-TasksFromAcceptedFindings.ps1`) also files `Re-fix AF-####`, whose ID is last in `tasks`, so
`tasks` would keep the old ID. The workflow's header and its "no accepted finding was without a task" summary
line also describe only first fixes.

## Acceptance criteria

- [ ] The rewrite replaces a renumbered ID wherever it stands in `tasks`, checked on a finding with `tasks: BL-001, BL-002`.
- [ ] The workflow's header and summary text are true of Re-fix tasks too.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
