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
completed:
---
# BL-3228 — Make the shutdown-grace open-connection test stop failing on a slow runner

## Goal

The test gives the same answer on a slow runner as on a fast one.

## Context

`SurlServerTests.DisposeAsync_DefaultShutdownGraceWithAnOpenConnection_WaitsItOutAndLeavesTheLingeringClose` (the `http` row) failed on Windows CI in PR 304 (run 53048227501, job 164266313522): line 46, `connection.LingeringCloseEnd.IsCancellationRequested` was true. The same commit passed in run 53045160048. Find the wall-clock dependence and drive it from the injected `TimeProvider`.

## Acceptance criteria

- [ ] The test depends on no real elapsed time, and the fast tests pass.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
