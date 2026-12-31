---
id: BL-3201
title: Fix the two dotnet format errors in the upstream test case unit tests
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitTests/UpstreamTestCaseLibtestsTests.cs, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests/UpstreamTestCasePrecheckSkipCountTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3201 — Fix the two dotnet format errors in the upstream test case unit tests

## Goal

`dotnet format Surl.slnx --verify-no-changes` reports no error.

## Context

Found by BL-3195 at e98a9038: a WHITESPACE error at `UpstreamTestCaseLibtestsTests.cs(113,37)` and a FINALNEWLINE error at `UpstreamTestCasePrecheckSkipCountTests.cs(26,2)`, both in `Conformance/Surl.Conformance.UpstreamTestCases.UnitTests`.

## Acceptance criteria

- [x] `dotnet format Surl.slnx --verify-no-changes` exits 0.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. dotnet format Surl.slnx --verify-no-changes exits 0; fixed with BL-3198
