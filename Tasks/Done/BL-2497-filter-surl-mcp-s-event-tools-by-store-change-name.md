---
id: BL-2497
title: Filter surl-mcp's event tools by store-change name
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2491, BL-2465]
touches: [Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: FR-060
created: 2026-12-09
completed: 2026-12-09
---
# BL-2497 — Filter surl-mcp's event tools by store-change name

## Goal

`surl-mcp`'s event tools (`get_events`, `wait_for_event`) take a `change` argument, so an agent finds store changes by
change name, as `SurlEventQuery.Change` (BL-2492) does for .NET and BL-2496 does for the control endpoint.

## Context

ADR-0200 decision 6 decides `surl-mcp` gains the `change` filter. Files: `EventToolFilter.cs` (reads the `store`
argument and builds the `SurlEventQuery`; read `change` beside it), `GetEventsTool.cs` and `WaitForEventTool.cs` (their
input schemas gain an optional string `change`). The argument accepts any valid change name (the `StoreChangeName`
rule); a valid name no event carries matches nothing. An invalid name is `isError: true` with the text `change must be
a lower-case name of letters, digits and single underscores`. Every filter given must match; leaving it out keeps
today's answers and the only schema change is the added property.

## Acceptance criteria

- [x] A test with a running server shows `get_events` with `store` `mail` and `change` `seeded` answering exactly the seeded events, and a valid change no event carries answering none.
- [x] A test shows `wait_for_event` with `change` returning the first matching event.
- [x] A test shows an invalid `change` answered `isError: true` with ADR-0200's text.
- [x] The tool-schema tests pass with expected JSON unchanged apart from the added optional `change` property on the two tools.
- [x] `dotnet build Application/Surl.Mcp.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- Filed by BL-2460 (ADR-0200 decision 6). The `--aihelp` text is BL-2493's.

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. get_events and wait_for_event take a change filter by store change name
