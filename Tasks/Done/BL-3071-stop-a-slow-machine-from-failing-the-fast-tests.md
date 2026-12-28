---
id: BL-3071
title: Stop a slow machine from failing the fast tests
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests/SurlServerTests.PlaintextAuthDispose.cs, Foundation/Surl.Protocol.Abstractions.UnitTests, Measure-CodeQuality.ps1, .github/workflows/ci.yml, .github/workflows/coverage-gate.yml, .github/workflows/release.yml]
requirement: NFR-005
created: 2026-12-28
completed: 2026-12-28
---
# BL-3071 — Stop a slow machine from failing the fast tests

## Goal

A test run on a slow or busy machine takes longer; it does not fail or lose a project's result.

## Context

Pull request 280 changed five table rows and failed twice on 2026-12-28, both times on a slow GitHub machine:

- CI run 52392773752, attempt 1, Windows: `DisposeAsync_PlaintextAuthServerOnAManualClockWithARefusedLoginWaiting_FinishesAtOnceWithoutTheClockMoving` took 2.042 s against a limit of 2 s on a real stopwatch.
- Coverage run 52392773737, attempt 1, shard 2: `vstest.console process failed to connect to testhost process after 90 seconds`, so `Surl.Extended.Protocol.Stomp.UnitTests` never ran.

BL-3067's lane also lost one project's result (Kafka) on Stewart's machine; its log was not kept.

In the main checkout `Surl.Protocol.Abstractions.UnitTests` took 12 minutes 24 seconds, against 13 to 30 seconds in a worktree. The main checkout holds 46 worktrees under `.claude/worktrees`, which some of its file searches may walk.

## Acceptance criteria

- [x] The dispose test tells "ended at once" from "waited for the 5 second grace period" without a limit a slow machine crosses, and still fails when a stopping server does not end the refusal delay (shown by undoing BL-2818's change locally).
- [x] Every workflow that runs `dotnet test` waits longer for a test host to start. No test, filter or hang timeout is weakened.
- [x] `Surl.Protocol.Abstractions.UnitTests` skips nested checkouts before it walks them, checks the same files as before, and its time in the main checkout is measured before and after. (After: see Notes; the new test build itself was not run in the main checkout.)
- [x] The Notes list any other fast test that fails by real time alone, with what was done about it.

## Notes

**Dispose test.** It now asserts that the server wrote the 401 refusal, and measures no time. A stop that ends the refusal
delay answers the refusal at once; a stop that waits out the grace period cancels the exchange, which writes nothing. With the
`RefusalDelayStop` registration in `ComposedServing` commented out it failed after 5 s: expected prefix `HTTP/1.1 401 `, actual
empty. Its `[Timeout]` went from 4 s to 60 s and only ends a hang. It was renamed to
`..._AnswersTheRefusalWithoutTheClockMoving`.

**Test host start.** `VSTEST_CONNECTION_TIMEOUT: 300` in `ci.yml`, `release.yml`, `coverage-gate.yml` and
`curl-port-phase-7.yml` (the last is outside `touches`). `Measure-CodeQuality.ps1` sets 300 for its run when the caller set
none, which also covers `gource.yml`. No job name, filter or hang timeout changed. No workflow was dispatched.

**Nested checkouts.** The cost was `ProtocolIsolationTests.ScannedFiles`, which listed the whole checkout, worktrees included,
and filtered afterwards, once for each project it looked up. It now never enters a folder the skip rule rejects.

- Main checkout, before, whole project: 12 m 46 s (1203 passed). `EveryHorizontalLibrary_ReferencesOnlyItsRow` alone took
  765 s, and eleven more tests 34 to 64 s each.
- Main checkout, the old and new search side by side over every top-level folder but `data` and `.vs`: 219, 18 and 23 files
  for the three patterns, the same lists; each old search took 12.5 to 16.4 s, each new one 0.1 s. The same lists in a worktree.
- The new test build was not run in the main checkout, which this lane may not write to. In a temporary copy of the
  repository holding five nested checkouts of source, the project took 32 s before and 11 s after.
- Main checkout, after, at commit `8ae7378f5`, measured by the coordinator: 11 s (1203 passed).

**Other fast tests that fail by real time alone** (from a search of the test sources, not a proof that there are no others):

- Two tests in `TelnetUpstreamTestCaseRepliesTests` cancel after 100 ms and then assert bytes: filed as BL-3072.
- Guards against a hang that a slow enough machine would cross, left as they are: 5 s in
  `UnitTestWebTransport.WaitForNoteAsync` and `UnixSocketConnectionListenerTests.DisposeAsync_WhileAnAcceptIsWaiting_...`;
  10 s in `CoapRequestFaultsTests.WaitForNoteAsync`, `OciRegistryServerHarness.WaitForCompleteResponseAsync` and the many
  `[Timeout(10000)]` and `WaitAsync(10 s)` uses.

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. A slow machine no longer fails the dispose test or waits out nested checkouts, and test hosts get 300 s to start.
