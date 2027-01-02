---
id: BL-3228
title: Make the shutdown-grace open-connection test stop failing on a slow runner
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests/SurlServerTests.ShutdownGrace.cs]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3228 — Make the shutdown-grace open-connection test stop failing on a slow runner

## Goal

The test gives the same answer on a slow runner as on a fast one.

## Context

`SurlServerTests.DisposeAsync_DefaultShutdownGraceWithAnOpenConnection_WaitsItOutAndLeavesTheLingeringClose` (the `http` row) failed on Windows CI in PR 304 (run 53048227501, job 164266313522): line 46, `connection.LingeringCloseEnd.IsCancellationRequested` was true. The same commit passed in run 53045160048. Find the wall-clock dependence and drive it from the injected `TimeProvider`.

## Acceptance criteria

- [x] The test depends on no real elapsed time, and the fast tests pass.

## Notes

The fault was in the test. `InFlightExchanges` ends each grace period by the first of the server clock and the system clock (BL-2808, deliberate), so with the default 5 s an exchange that took over 5 real seconds to end after being given up had its lingering close ended. The test is now two: the default grace is seen as a 5 s timer on the server clock, and the lingering close is checked with a 77 min grace run out on the manual clock, which no run can spend on the system clock. The remaining real-time limits are hang guards. No production change.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. the shutdown-grace open-connection tests run their grace on the server's clock
