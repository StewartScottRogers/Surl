---
id: BL-3074
title: Stop the MCP HTTP/3 tests from waiting out the shutdown grace period
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Mcp.UnitTests/SurlyRecipeWsExtendedConnectTests.cs]
requirement: none
created: 2026-12-28
completed:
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

- [ ] Both tests assert what they did before, take no more than about a second each, and their time limits only end a hang.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
