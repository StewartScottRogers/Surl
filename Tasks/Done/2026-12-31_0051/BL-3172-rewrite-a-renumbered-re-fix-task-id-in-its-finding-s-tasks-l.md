---
id: BL-3172
title: Rewrite a renumbered Re-fix task ID in its finding's tasks list when releasing audit findings
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release-approved-findings.yml, .github/workflows/gource.yml]
requirement: none
created: 2026-12-30
completed: 2026-12-30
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

- [x] The rewrite replaces a renumbered ID wherever it stands in `tasks`, checked on a finding with `tasks: BL-001, BL-002`.
- [x] The workflow's header and summary text are true of Re-fix tasks too.

## Notes

- The rewrite now replaces the old ID (whole word) anywhere on the `task:` and `tasks:` lines. Checked by running the
  workflow's own rewrite line on made-up findings, LF and CRLF, in Windows PowerShell; no workflow was dispatched.
- Also added `Gap/Scorecards/history.json` and `Gap/Findings` to the data.json inputs in gource.yml's header.
- Not changed (outside touches): the comment above `releaseFindings` in `.github/board/site/index.html` still says an
  empty input means every accepted finding without a task.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A renumbered Re-fix task ID is now rewritten wherever it stands in a finding's task and tasks lines.
