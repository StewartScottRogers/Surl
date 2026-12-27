---
id: BL-3028
title: Guard the upstream test cases on osx-x64 with a passing list
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3020]
touches: [Documentation/Conformance, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Conformance/Surl.Conformance.UnitLibrary/CLAUDE.md, Documentation/Product, Documentation/Planning/Decisions, README.md]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3028 — Guard the upstream test cases on osx-x64 with a passing list

## Goal

A release's `Conformance against the published osx-x64` job fails when an upstream case that passed on that platform stops passing.

## Context

`Documentation/Conformance` has no `upstream-test-cases-passing.osx-x64.txt`, so on `macos-15-intel` no case that fails or
times out fails the job (found by BL-3020). Run 52001192615 played the cases there three times with identical results and
wrote a passing list of 1336 lines in its `measured-*` artifacts; later release runs upload their results as
`upstream-test-case-results-osx-x64`. Adding a platform also touches `Upstream-Test-Case-Pass-Rate.md`, its release rows
and the tests that pin the platforms (`UpstreamTestCasePassRateStatementTests`, ADR-0080 decision 5).

## Acceptance criteria

- [x] The passing list for `osx-x64` is committed, taken from a CI run named in the Notes.
- [x] A dry run of `release.yml` passes with the list, and the pass-rate table states the platform's rate.

## Notes

- 2026-12-26: The list is `upstream-test-cases-passing.osx-x64.txt` from the artifact
  `upstream-test-case-results-osx-x64` of CI run 52016721896 (commit `af88bd80`), copied unchanged: 1336 lines,
  SHA-256 `5CB844EC4E68...`, the same git blob as the artifact. Its cases are the same as `osx-arm64`'s.
- The guard: `release.yml`'s conformance job already runs the suite for `osx-x64`, and the test compares against the
  list when the file exists, so the workflow is unchanged.
  `CommittedPassingList_OneListedCaseStopsPassing_IsARegressionNamingIt` shows on each committed list that one listed
  case failing is a regression.
- Release rows of published versions are unchanged: no run of theirs measured `osx-x64`.
- What to check in the next factory merge pull request's release dry run, before ticking the second box:
  1. `Conformance against the published osx-x64` is green.
  2. Its step `upstream-test-cases` log has no `No passing list at` line.
  3. Its artifact `upstream-test-case-results-osx-x64` has `upstream-test-case-results.osx-x64.txt` with 1336 `pass`,
     0 `fail`, 677 `skip`.
  4. The `pass-rate` job's summary shows the `osx-x64` row: 1,336 of 1,336, 100.0%.
- 2026-12-26: Run 52025704593, the `Release` dry run of pull request 269, passed all four checks: the job is green, its log has
  no `No passing list at` line, the results are 1336 `pass`, 0 `fail`, 677 `skip` (the same file as run 52016721896's), and the
  summary has the `osx-x64` row.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for the next factory merge pull request's release dry run
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Done. A release now fails when a listed upstream case stops passing on osx-x64
