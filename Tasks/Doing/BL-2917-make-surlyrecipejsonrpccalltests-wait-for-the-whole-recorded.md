---
id: BL-2917
title: Make SurlyRecipeJsonRpcCallTests wait for the whole recorded request before asserting its body
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-17
completed:
---
# BL-2917 — Make SurlyRecipeJsonRpcCallTests wait for the whole recorded request before asserting its body

## Goal

`SurlyRecipeJsonRpcCallTests.TheRecordedExchange_ShowsThePostTheRecipeSentAndTheBodyAnswered` passes every run on every platform.

## Context

In CI run 50023727549 (2026-12-17, `attempts=3`, commit `b963bd1b5`), the test (`Application/Surl.Api.UnitTests`, around line 63) failed in "Build and test (ubuntu-latest, attempt 1)" and passed in attempts 2 and 3. The recorded request bytes did not end with the posted JSON body. That points to the test reading the exchange event before the whole request was captured, or to the event being published before the body is read. Find which. If the server publishes an exchange before it has the whole request, that is a production defect a stand-in user would also hit: fix it there, not in the test. The test results artifact `test-results-ubuntu-latest-attempt-1` of that run has the trx.

## Acceptance criteria

- [ ] The Log names the cause: test ordering, or the exchange event published before the whole request is read.
- [ ] The fix is in the code at fault, with no added sleep or retry, and the time-dependent part uses the injected `TimeProvider`.
- [ ] The test passes 50 consecutive local runs (`dotnet test --filter` on it in a loop) and the fast suite is green.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
