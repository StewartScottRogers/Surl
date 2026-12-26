---
id: BL-3028
title: Guard the upstream test cases on osx-x64 with a passing list
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3020]
touches: [Documentation/Conformance, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-26
completed:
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

- [ ] The passing list for `osx-x64` is committed, taken from a CI run named in the Notes.
- [ ] A dry run of `release.yml` passes with the list, and the pass-rate table states the platform's rate.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
