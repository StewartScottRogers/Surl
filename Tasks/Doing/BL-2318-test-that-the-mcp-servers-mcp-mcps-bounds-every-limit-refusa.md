---
id: BL-2318
title: Test that the MCP servers (mcp, mcps) bounds every limit refusal's write by one second
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Surl.McpServing.UnitTests, Surl.Composition.UnitTests]
requirement: NFR-017
created: 2026-12-02
completed:
---
# BL-2318 — Test that the MCP servers (mcp, mcps) bounds every limit refusal's write by one second

## Goal

The MCP servers (mcp, mcps) has a test that stalls the client's reads at each limit of ADR-0006 section 5 and shows the refusal write is bounded by one second on the exchange's `TimeProvider`, then a graceful close.

## Context

Filed by BL-2315: its spanning test lists this server as a known gap (NFR-017). Start from `StalledWriteConnection` in the HTTP, WebSocket and HTTP proxy test projects and fix the server if the write is unbounded; remove the server from the gap list in `LimitRefusalWriteDeadlineCoverageTests`.

## Acceptance criteria

- [ ] A test in `Surl.McpServing.UnitTests` fails when the refusal write at any limit takes more than one second on the fake clock.

- [ ] The server moves from the gap list to the coverage table in `LimitRefusalWriteDeadlineCoverageTests`.

## Notes

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
