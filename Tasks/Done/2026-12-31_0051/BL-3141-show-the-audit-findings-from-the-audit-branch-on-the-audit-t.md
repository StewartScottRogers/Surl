---
id: BL-3141
title: Show the audit findings from the audit branch on the Audit tab
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3162, BL-3163]
touches: [.github/board/site/index.html, .github/board/fixtures/audit-tree.json, .github/board/fixtures/findings]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3141 — Show the audit findings from the audit branch on the Audit tab

## Goal

The Audit tab lists the findings on the `audit` branch as a kanban, read-only.

## Context

Model: `findingColumns`, `findingFolds` and the finding reading code in Curl's board page, including the
`?auditBranch=`, `?audit=` and `?findings=` overrides and Curl's `.github/board/fixtures` (invent Surl fixtures;
never copy its findings). The format is `Audit/Findings/README.md`. The page's refresh interval grows with its
`sources` array, which keeps it within GitHub's rate limit.

## Acceptance criteria

- [x] Columns Waiting for you, Approved, Fixed awaiting re-audit, Deferred and Blocked, and folds Rejected and Closed, each hold the fixture findings their status says.
- [x] An `accepted` finding whose every task is in `Tasks/Done` or its archives shows under Fixed, awaiting re-audit.
- [x] Opening a card shows the finding's evidence, reproduction and task links; finding text is inserted as text, never as HTML.
- [x] With no finding files the tab says "No findings yet."; with no `audit` branch (404) it says the branch does not exist. Neither shows an error banner.
- [x] The Tasks tab draws the same as before with the existing fixtures.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The Audit tab lists the audit branch's findings as a read-only kanban
