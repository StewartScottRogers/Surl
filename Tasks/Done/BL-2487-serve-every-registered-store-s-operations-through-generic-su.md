---
id: BL-2487
title: Serve every registered store's operations through generic surl-mcp tools
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2465, BL-2486]
touches: [Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2487 — Serve every registered store's operations through generic surl-mcp tools

## Goal

An AI agent lists a running server's stores and operations and runs any operation through the generic `surl-mcp`
tools ADR-0200 names. Every existing tool's schema and answers are unchanged.

## Context

ADR-0200 decision 5, ADR-0103, ADR-0124 decision 8. Tools live in `Application/Surl.Mcp.UnitLibrary` as one
`*Tool.cs` each (see `ReadKeyTool.cs`, `SeedMailTool.cs`, `RunningServerTool.cs`). Add the generic tools ADR-0200
names, for example `list_store_operations` and `run_store_operation`. They take the server id as the other running-
server tools do and call BL-2486's `SurlServer` members. Results are written as JSON through an MCP implementation
of the result writer, as `ReadBackJson.cs` writes reads. A refusal is `isError: true` with ADR-0200's text, and a bad
argument shape is refused by the input schema where JSON Schema can say it.

`surl-mcp` runs built-in servers only, so the tools serve the built-in stores' operations (BL-2479 to BL-2483).
Register the tools wherever the existing tools are listed.

## Acceptance criteria

- [x] Tests show the listing tool answering, as ADR-0200's JSON, exactly the stores and operations `SurlServer.DescribeStores` (BL-2486) gives for a running server, so it serves every built-in store's operations as they land.
- [x] A test seeds a mail message with the generic tool and reads it back with the existing `read_message` tool.
- [x] Tests show an unknown store, an unknown operation and a bad argument answered `isError: true` with ADR-0200's text.
- [x] Every existing tool test, the tool-list and schema tests included, passes with expected JSON unchanged apart from the added tools.
- [x] `dotnet build Application/Surl.Mcp.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: an agent seeds a store `surl-mcp` gains later with no new tool.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): tools `list_store_operations` (`server_id`; text is the JSON `GET /v1/stores` answers) and `run_store_operation` (`server_id`, `store`, `operation`, optional `arguments` object; text is the `200` body's JSON); a refusal is `isError: true` with the exception's message.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): no longer depends on BL-2484. The tools call `SurlServer.DescribeStores` and `RunStoreOperationAsync` (BL-2486), which read `ComposedStores`' held stores whether or not `ComposedStores` is built from the registry yet; criterion 1 now compares with `DescribeStores` rather than a fixed list, so it does not wait for every store move. Touches unchanged (the `Surl.Mcp` projects); it serialises with BL-2465 and BL-2497 there.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered: list_store_operations and run_store_operation tools; Measure-CodeQuality 0 failing for Surl.Mcp.UnitLibrary and Surl.Mcp.
- 2026-12-09: Doing -> Done. surl-mcp lists and runs any store's operations through list_store_operations and run_store_operation
