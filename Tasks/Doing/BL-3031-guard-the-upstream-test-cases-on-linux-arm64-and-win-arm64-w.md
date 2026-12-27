---
id: BL-3031
title: Guard the upstream test cases on linux-arm64 and win-arm64 with passing lists
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3028]
touches: [Documentation/Conformance, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-26
completed:
---
# BL-3031 — Guard the upstream test cases on linux-arm64 and win-arm64 with passing lists

## Goal

A release's conformance jobs for `linux-arm64` and `win-arm64` fail when an upstream case that passed on that platform stops passing.

## Context

Found by BL-3028, which did this for `osx-x64`: these two platforms run the same conformance job and have no passing list, so a regression there fails nothing. Their release runs upload `upstream-test-case-results-<rid>`. Follow BL-3028's commit for everything that lists the platforms.

## Acceptance criteria

- [ ] Both passing lists are committed unchanged from a CI run named in the Notes, after two runs with the same results.
- [ ] A dry run of `release.yml` passes with the lists, and the pass-rate table states both platforms' rates.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
