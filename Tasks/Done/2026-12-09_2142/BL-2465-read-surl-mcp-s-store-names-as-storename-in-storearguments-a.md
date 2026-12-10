---
id: BL-2465
title: Read surl-mcp's store names as StoreName in StoreArguments and EventToolFilter
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2464]
touches: [Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2465 — Read surl-mcp's store names as StoreName in StoreArguments and EventToolFilter

## Goal

`surl-mcp`'s `stores` tool argument and the `store` event filter are read into `StoreName`, and
`Surl.Mcp.UnitLibrary` no longer enumerates `StoreKind`, with every tool schema and answer unchanged.

## Context

ADR-0200 decision 1, ADR-0195 decision 8, ADR-0164 decision 8. `Application/Surl.Mcp.UnitLibrary/StoreArguments.cs`
and `EventToolFilter.cs` map names with `Enum.GetValues<StoreKind>()` and `JsonNamingPolicy.SnakeCaseLower`. Read
the names into `StoreName` and pass them to BL-2464's `Surl.Api` members. Tool input schemas list the store names
the schema lists today (the well-known names in ordinal order), unless ADR-0200 decides `surl-mcp` lists more.
`surl-mcp` runs only built-in servers, so there is no custom store to list.

## Acceptance criteria

- [x] `grep -rn "StoreKind" Application/Surl.Mcp.UnitLibrary --include=*.cs` finds nothing.
- [x] `StoreSetToolsTests`, `StoreEventFilterTests` and the tool-schema tests pass with their expected JSON unchanged.
- [x] `dotnet build Application/Surl.Mcp.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Mcp.UnitLibrary`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: no behaviour change. It removes one of the switches a new store would have needed.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 1 (BL-2460): no change to this task; `surl-mcp` lists the 13 well-known names in ordinal order and calls the `StoreName` overloads of BL-2464.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. surl-mcp reads store names as StoreName in StoreArguments and EventToolFilter; answers unchanged
