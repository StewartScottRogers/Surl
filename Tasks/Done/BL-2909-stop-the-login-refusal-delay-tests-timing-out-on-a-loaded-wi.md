---
id: BL-2909
title: Stop the login-refusal delay tests timing out on a loaded Windows CI runner
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Authentication.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2909 — Stop the login-refusal delay tests timing out on a loaded Windows CI runner

## Goal

The three refusal-delay stop tests in `Foundation/Surl.Authentication.UnitTests/RefusalDelayStopTests.cs` pass reliably on a loaded CI runner, so `Build and test (windows-latest)` no longer fails on them by chance.

## Context

CI run 49052526881 (`ci.yml` on `factory/phase-1` at `6f5baa880`, 2026-12-12) failed `Build and test (windows-latest)` on just these three tests, each "timed out after 5000ms":
- `Stop_WhileARefusalDelayWaits_EndsItAndTheRefusalIsStillAnswered`
- `Stop_BeforeARefusalDelayStarts_EndsItAtOnce`
- `CancellationToken_CancelledWhileARefusalDelayWaits_StillThrows`

They came with BL-2818 (`6fbe32128`), passed in earlier CI runs at the same code, and pass locally, so the 5-second method timeout is racing the runner's load, or the tests wait on something that only happens in time when the machine is idle. Find which. Tests must use a fake `TimeProvider` and deterministic signals (a `TaskCompletionSource` the code under test completes), never wall-clock waits or `Thread.Sleep`.

## Acceptance criteria

- [x] Each of the three tests waits only on a signal the code under test raises, or on a fake `TimeProvider` advanced by the test, never on real elapsed time.
- [x] If a method timeout stays, it is only a hang guard and well above any normal run (say 30 s), and the reason is written beside it.
- [x] Running `RefusalDelayStopTests` 50 times in a row (`dotnet test --filter ... ` in a loop) with the rest of the fast suite running alongside shows no failure; record the command and result in Notes.
- [x] `Surl.Authentication.UnitLibrary` stays at 100% line and branch coverage if production code changes.

## Notes

Cause: the production delay (`DelayRefusalAsync`, linked token over `RefusalDelayStop` and the caller's) has no race: a stop or cancel before or after the `Task.Delay` timer exists ends it the same way. The tests only raced the 5 s `[Timeout]` against runner load (thread-pool/JIT stalls), and two of them did not know whether the delay was waiting yet. Fix (tests only): `ManualTimeProvider.FirstTimerCreated` is a signal the code under test raises when its delay starts; the tests await it, and the timeout is now a 30 s hang guard with its reason beside it. No production change, so no coverage change.

Stress: 50 consecutive `dotnet test Foundation/Surl.Authentication.UnitTests --no-build --filter "FullyQualifiedName~RefusalDelayStopTests"` runs while the whole fast suite (`dotnet test Surl.slnx --no-build --filter "TestCategory!=Integration"`, 106 projects, 0 failed) ran alongside: 0 failures.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Tests wait on the clock's timer-created signal; 30 s hang guard; 50-run stress clean
