---
id: BL-3074
title: Stop the MCP HTTP/3 tests from waiting out the shutdown grace period
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Mcp.UnitTests/SurlyRecipeWsExtendedConnectTests.cs, Application/Surl.Mcp.UnitTests/Surl.Mcp.UnitTests.csproj, Application/Surl.Api.UnitTests/StopsServerByMovingItsClock.cs]
requirement: none
created: 2026-12-28
completed: 2026-12-28
---
# BL-3074 — Stop the MCP HTTP/3 tests from waiting out the shutdown grace period

## Goal

The HTTP/3 tests of `Surl.Mcp.UnitTests` finish in about a second instead of waiting out the shutdown grace period.

## Context

Found by BL-3073. The two `StartServer_ExtendedConnectOverHttp3...` tests in `SurlyRecipeWsExtendedConnectTests` leave the
client's HTTP/3 connection open, so stopping the server waits `ServingEngine.DefaultShutdownGracePeriod` (5 s); each took 5 s
on 2026-12-28. BL-3073 solved it in `Surl.Api.UnitTests` by moving the server's clock while disposing
(`StopsServerByMovingItsClock`).

## Acceptance criteria

- [x] Both tests assert what they did before, take no more than about a second each, and their time limits only end a hang.

## Notes

`McpTestHost` already takes a `TimeProvider`, so no production code changed. The two tests give it a `ManualTimeProvider` and
dispose it through `Surl.Api.UnitTests`' `StopsServerByMovingItsClock`, linked into the project like the other seams; it now
takes any `IAsyncDisposable`. The patience is 2 minutes (was 30 s) and now also cancels the `wait_for_event` call, whose own
`timeout_ms` runs on the manual clock and so no longer fires.

Times on 2026-12-28, both tests together, three runs each: before, 5 to 6 s on two processors and 5 s on all; after, 0.1 to
0.9 s on two processors and 0.7 to 0.9 s on all.

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. The two MCP HTTP/3 tests dispose their host on a manual clock and take under a second.
