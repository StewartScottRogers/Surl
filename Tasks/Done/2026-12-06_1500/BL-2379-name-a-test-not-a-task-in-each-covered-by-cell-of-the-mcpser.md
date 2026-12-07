---
id: BL-2379
title: Name a test, not a task, in each Covered by cell of the McpServer matrix
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/McpServer.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2379 — Name a test, not a task, in each Covered by cell of the McpServer matrix

## Goal

No "Covered by" cell in `Documentation/Conformance/Extended/McpServer.md` names a task; each names the test(s) that cover the row.

## Context

Split from BL-2372 (2026-12-04), which brought the roadmap up to date and found the extended matrices' "Covered by" cells still naming tasks. In this file 86 table rows mention a `BL-` ID. For each, find the covering test in the `Surl.Extended.Protocol.McpServer` `.UnitTests` project (or an `Integration` test) with `grep`, and write its class and method name in the cell. A row whose behaviour is another library's (the bus, `Surl.WebSocket`, `ImplicitTlsSchemeServer`) names the test there. Never guess a test name; a row no test covers is reported in Notes, not claimed. Task IDs may stay in prose that explains history, but not as what covers a row.

## Acceptance criteria

- [x] Every table row in `Documentation/Conformance/Extended/McpServer.md` whose "Covered by" cell named a task now names a test, and `grep` finds each named test.
- [x] Rows no test covers are listed in Notes.

## Notes

All 86 rows now name tests (each name grepped in the repository). Four rows have no test and are marked UNCOVERED, with BL-2388 filed for them: MCP:Base-8, MCP:Surl-Http-5, MCP:Errors-2, MCP:Surl-Limits-2. Partly covered, and the gap is in BL-2388: MCP:Tools-11 (HTTP half), MCP:Base-7 (only `tools/list` params), MCP:Surl-Auth-1 (bad token under `--allow-anonymous`). MCP:Surl-Auth-2 and MCP:Surl-Auth-3 name the Surl.Authentication policy tests, as the server delegates to that policy.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. Every Covered by cell of the McpServer matrix names a test; 4 uncovered rows filed as BL-2388
