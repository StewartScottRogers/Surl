---
id: BL-2654
title: Expose --webdav to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2653]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.WebDav.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2654 — Expose --webdav to the in-process hosts

## Goal

A .NET test sets the `SurlServerOptions` member ADR-0213 names, and an agent passes `--webdav` through `start_server`. Each lists a folder with `PROPFIND`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 14 (the recipe's C# and agent twins). ADR-0213 (BL-2650) names the member. BL-2653 added the option. Later WebDAV writes need no new option (`--allow-uploads` is already a member), so this task covers the hosts for the whole WebDAV chain.

## Acceptance criteria

- [x] The member exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.WebDav.cs`, through the fake listener with `Files` holding two files and a folder, gets a `207` from `PROPFIND` with `Depth: 1` listing all three.
- [x] A test in `StartServerToolTests.cs` starts a server with `--webdav` in `arguments` (or the field ADR-0213 decided), puts a file with `put_file`, and `get_exchanges` shows the `207` listing it.
- [x] `Application/Surl.Api/CLAUDE.md` names the member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; the member is SurlServerOptions.WebDav (bool); writes use the existing AllowUploads; the webdav store's operations reach hosts through DescribeStores, RunStoreOperationAsync and surl-mcp's run_store_operation (BL-2786).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. WebDAV exposed as SurlServerOptions.WebDav and through start_server; Surl.Api measured 100% line and branch
