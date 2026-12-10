---
id: BL-2533
title: Align the MCP tool, control route and Surl.Api property inventories with the code
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2532]
touches: [README.md, Application/Surl.Mcp/README.md, Application/Surl.Api/README.md, Documentation/Wiki/Surl-As-A-Stand-In.md, Documentation/Wiki/Glossary.md, Application/Surl.Mcp.UnitLibrary/GetEventsTool.cs, Application/Surl.Mcp.UnitLibrary/PutFileTool.cs, Application/Surl.Mcp.UnitLibrary/SeedMailTool.cs, Application/Surl.Mcp.UnitLibrary/PublishMessageTool.cs, Application/Surl.Mcp.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2533 — Align the MCP tool, control route and Surl.Api property inventories with the code

## Goal

Every list of surl-mcp tools, control endpoint routes and `Surl.Api` properties names exactly what the code registers,
and each tool's description leads with the limit that applies.

## Context

From the 2026-12-10 alignment audit (outside the store system):
5. Root `README.md:560-568` tool table omits `set_file_read_only`, `list_store_operations`, `run_store_operation`, and
   `Glossary.md:83` says it lists every one; `Surl.Mcp/README.md:23-82` omits the two store tools (`Program.cs:193-194`);
   `Surl-As-A-Stand-In.md:428-436` omits `set_file_read_only`; its route list (`:394-411`) omits `PUT`/`DELETE
   /v1/read-only-files/{path}` (`ControlEndpoint.cs:112-113`).
6. `Surl.Mcp/README.md:31-38` and `GetEventsTool.cs`'s description omit the `change` filter (`EventToolFilter.cs:43`).
7. `README.md:544` and `Surl.Api/README.md:31` say every property is a spelling of a `surl` option; several are not
   (`RecordExchanges`, `MaxRecorded*`, `HookTimeLimit`, `Files`, `Log`, `ProtocolServers`, `Stores`,
   `AreExtensionsTurnedOn`, `TimeProvider`).
8. `Surl.Api/README.md:38-56` lacks rows for `Groups`, `MailDomains`, `Mailboxes`, `MailboxFiles`, `MailAliases`,
   `MailCatchAlls`, `MailDeliveredTo`, `SharedFolders`, `Shares`, `ShareAccess`, `Buckets`, `Topics`, `Queues`,
   `TopicMaps`, `TopicAccess` (`SurlServerOptions.cs`).
9. `README.md:28-46` and `:674-676` give dated figures (test count, latest release `v0.1.12`) under headings that read as
   current; `git tag` shows later releases.
11. `PutFileTool.cs:22`, `SeedMailTool.cs`, `PublishMessageTool.cs` lead with "at most 16 MiB" before the 4 MiB cap that binds.

## Acceptance criteria

- [ ] Each list names exactly what `Program.cs` registers and `ControlEndpoint.cs` maps, checked by hand against them; if a
      test can pin a README list cheaply (as other completeness tests do), add one.
- [ ] `get_events`' description and the Mcp README name the `change` filter.
- [ ] The "every property is an option" claims say what is true, and the Api README has a row for each property listed above.
- [ ] Dated figures are dated or replaced by links, and none reads as current when it is not.
- [ ] The three tool descriptions lead with the limit that binds; any test pinning their text is updated.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Mcp.UnitLibrary` reports 0 failing members.

## Log

- 2026-12-10: Created by the coordinator from the alignment audit (findings 5, 6, 7, 8, 9, 11).
- 2026-12-10: Coordinator: BL-2529 added `SurlServer.StopFailure` and exit 23 for a store save failure at stop but left the Surl.Api README alone (BL-2531's file); document both in the README here.
- 2026-12-10: Backlog -> Doing.
