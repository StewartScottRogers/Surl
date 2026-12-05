---
id: BL-2388
title: Add tests for the McpServer matrix rows no test covers
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.McpServer.UnitTests, Protocols/Http/Surl.Extended.Protocol.McpServer.UnitLibrary, Protocols/Http/Surl.McpServing.UnitTests, Protocols/Http/Surl.McpServing.UnitLibrary, Documentation/Conformance/Extended/McpServer.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2388 — Add tests for the McpServer matrix rows no test covers

## Goal

Every row of `Documentation/Conformance/Extended/McpServer.md` that BL-2379 left marked uncovered is covered by a test, and its "Covered by" cell names that test.

## Context

Found by BL-2379 (2026-12-04) while naming the covering test for each row of the McpServer matrix. Rows with no test in `Surl.Extended.Protocol.McpServer.UnitTests`, `Surl.McpServing.UnitTests` or the `Integration` tests:

- MCP:Base-8: the server sends no request or notification of its own. Assert that a full session (initialize, tools/list, tools/call) writes only responses.
- MCP:Surl-Http-5: checks run in ADR-0111 decision 4.2's order (head, path, `Origin`, authorization, method, headers and session, body). Needs tests for each adjacent pair, e.g. a foreign `Origin` without a token is `403` not `401`; an unauthorized wrong-method request is `401` not `405`.
- MCP:Errors-2: `-32002` is never sent. Assert no request path of this server answers it (for example an unknown `resources/read` is `-32601`, not `-32002`).
- MCP:Surl-Limits-2: at most 16 requests in flight per HTTP session; a 17th waits. `McpHttpSession.MaximumConcurrentRequests` has no test (only the stdio session's `McpStreamSessionTests.RunAsync_SixteenCallsRun_ReadsTheNextMessageOnlyOnceOneFinishes` does).
- Partial: MCP:Tools-11 (HTTP half is Surl-Limits-2), MCP:Base-7 (`_meta` is only tested for `tools/list` params, `McpListCursorTests`), MCP:Surl-Auth-1 (a bad token under `--allow-anonymous` is not tested as refused).

Tests go in `Protocols/Http/Surl.Extended.Protocol.McpServer.UnitTests` (the harness `McpHttpHarness` and `McpProtocolServerTests` show the pattern).

## Acceptance criteria

- [x] A test exists for each of MCP:Base-8, MCP:Surl-Http-5, MCP:Errors-2 and MCP:Surl-Limits-2, and passes.
- [x] Tests exist for the partial rows' missing halves (HTTP 16 in flight, `_meta` on other methods, bad token under `--allow-anonymous`).
- [x] Each row's "Covered by" cell in `Documentation/Conformance/Extended/McpServer.md` names its test and no longer says UNCOVERED.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Every McpServer matrix row has a covering test; resources/* with no resource registered now -32601
