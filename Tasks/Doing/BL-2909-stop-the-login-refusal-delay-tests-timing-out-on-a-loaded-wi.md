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
completed:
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

- [ ] Each of the three tests waits only on a signal the code under test raises, or on a fake `TimeProvider` advanced by the test, never on real elapsed time.
- [ ] If a method timeout stays, it is only a hang guard and well above any normal run (say 30 s), and the reason is written beside it.
- [ ] Running `RefusalDelayStopTests` 50 times in a row (`dotnet test --filter ... ` in a loop) with the rest of the fast suite running alongside shows no failure; record the command and result in Notes.
- [ ] `Surl.Authentication.UnitLibrary` stays at 100% line and branch coverage if production code changes.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
