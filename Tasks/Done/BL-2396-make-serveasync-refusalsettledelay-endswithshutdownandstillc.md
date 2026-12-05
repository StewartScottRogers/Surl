---
id: BL-2396
title: Make ServeAsync_RefusalSettleDelay_EndsWithShutdownAndStillClosesTheConnection pass every time
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2396 — Make ServeAsync_RefusalSettleDelay_EndsWithShutdownAndStillClosesTheConnection pass every time

## Goal

`ServingEngineTests.ServeAsync_RefusalSettleDelay_EndsWithShutdownAndStillClosesTheConnection` passes on every run, on every platform CI uses, because the race it lost is closed in the engine or the test.

## Context

The test (`Foundation/Surl.Core.UnitTests/ServingEngineTests.Limits.cs:212`) failed once on
2026-12-04 in PR #177's "Publish win-arm64" job (run 47450382645, job 145450335249):
`Assert.IsTrue(connection.Disposed)` in `InMemoryConnectionWaits.WaitUntilDisposedAsync`
(`InMemoryConnectionWaits.cs:22`) after its 10 s wait. Nothing in that PR touched
`Surl.Core`.

The test connects one held connection, waits for its exchange, connects a second that the
one-connection limit refuses, then stops the harness before the refusal's
`RefusalSettleDelay` timer fires, and expects the refused connection to be disposed. The
refused connection is never closed in the failing run. Look for an ordering gap: the
refusal may not yet be registered when `StopAsync` runs (the test does not wait for the
settle timer to be armed, as the sibling test at line 189 does with
`harness.Time.TimersCreated`), or shutdown may cancel the settle delay without the path
that disposes the connection.

If the engine can leak a refused connection on shutdown, that is a bug to fix with a
failing test first. If only the test is racy, make it wait for the state it needs.

## Acceptance criteria

- [x] Notes name the cause, with the code path it comes from.
- [x] The engine disposes a refused connection on shutdown whatever the order of the refusal and the stop, proved by a deterministic test (or Notes show from the code that it already does, and the test now waits for the state it depends on).
- [x] The test passes 200 times in a row locally (`dotnet test Foundation/Surl.Core.UnitTests --filter "FullyQualifiedName~RefusalSettleDelay"` in a loop), and `Surl.Core.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Cause: a test race, not an engine leak. `harness.Listener.Connect(refused)` only queues the connection; the engine sees it when `AcceptConnectionAsync` (`ServingEngine.cs`) returns from `listener.AcceptAsync`. If `StopAsync` cancels `StopAcceptingToken` before the accept loop has taken the queued connection, the engine never holds it, so nothing can dispose it (a real listener's disposal closes its backlog). Once the engine has accepted it, `RefuseAsync` always reaches its final `connection.DisposeAsync()`: `SettleBeforeRefusalAsync` swallows the cancelled settle delay and the writer step is bounded by the shutdown token. The sibling test at line 189 already waits for the settle timer; this test did not.

Fix: the test now waits for `harness.Time.TimersCreated(before + 1)` (the settle timer, armed only once the engine runs `RefuseAsync`) before stopping. No engine change. 200 consecutive local runs of `FullyQualifiedName~RefusalSettleDelay`: 0 failures. Surl.Core.UnitLibrary is unchanged.
Cause: a test race, not an engine leak. `harness.Listener.Connect(refused)` only queues the connection; the engine sees it when `AcceptConnectionAsync` (`ServingEngine.cs`) returns from `listener.AcceptAsync`. If `StopAsync` cancels `StopAcceptingToken` before the accept loop has taken the queued connection, the engine never holds it, so nothing can dispose it (a real listener's disposal closes its backlog). Once the engine has accepted it, `RefuseAsync` always reaches its final `connection.DisposeAsync()`: `SettleBeforeRefusalAsync` swallows the cancelled settle delay and the writer step is bounded by the shutdown token. The sibling test at line 189 already waits for the settle timer; this test did not.

Fix: the test now waits for `harness.Time.TimersCreated(before + 1)` (the settle timer, armed only once the engine runs `RefuseAsync`) before stopping. No engine change. 200 consecutive local runs of `FullyQualifiedName~RefusalSettleDelay`: 0 failures. Surl.Core.UnitLibrary is unchanged.
## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Test race closed: the test now waits for the refusal's settle timer before stopping; engine already disposes an accepted refusal on shutdown
