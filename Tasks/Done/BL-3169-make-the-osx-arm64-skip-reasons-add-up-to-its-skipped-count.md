---
id: BL-3169
title: Make the osx-arm64 skip reasons add up to its skipped count in the pass-rate page
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3169 — Make the osx-arm64 skip reasons add up to its skipped count in the pass-rate page

## Goal

The `osx-arm64` rows of the pass-rate page agree: the skip reasons add up to the Skipped count.

## Context

Found by BL-3150: the `osx-arm64` skip reasons add to 697, its "Current" row says 677. The Gap findings are written from these tables. The figures must come from a fresh run on that platform (the workflow that records them), never from editing a number to fit.

## Acceptance criteria

- [x] Both tables agree for `osx-arm64`, with the run that produced them named on the page.

## Notes

- Done 2026-12-30: the osx-arm64 row and skip reasons are from CI run 52884560699 (commit 5436e453); they add up to 677.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. osx-arm64 rows agree (677 skipped), from CI run 52884560699
