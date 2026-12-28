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
completed:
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

- [ ] The dispose test tells "ended at once" from "waited for the 5 second grace period" without a limit a slow machine crosses, and still fails when a stopping server does not end the refusal delay (shown by undoing BL-2818's change locally).
- [ ] Every workflow that runs `dotnet test` waits longer for a test host to start. No test, filter or hang timeout is weakened.
- [ ] `Surl.Protocol.Abstractions.UnitTests` skips nested checkouts before it walks them, checks the same files as before, and its time in the main checkout is measured before and after.
- [ ] The Notes list any other fast test that fails by real time alone, with what was done about it.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
