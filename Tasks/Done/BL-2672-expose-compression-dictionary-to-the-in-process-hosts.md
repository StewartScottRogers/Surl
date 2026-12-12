---
id: BL-2672
title: Expose --compression-dictionary to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2671]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.CompressionDictionary.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2672 — Expose --compression-dictionary to the in-process hosts

## Goal

A .NET test sets the `SurlServerOptions` member ADR-0214 names, and an agent passes the option through `start_server`. Each sees `Use-As-Dictionary` on the dictionary file and a `dcz` answer to a matching request.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. The C# twin wants "`Use-As-Dictionary` and `dcb`/`dcz` answers as `SurlServerOptions` settings"; the agent twin wants "a surl-mcp `start_server` opt-in". BL-2671 added the option.

## Acceptance criteria

- [x] `start_server` gains no field: the option goes through its existing `arguments` (ADR-0214 decision 9), so `Surl.Mcp.UnitLibrary` is not changed.
- [x] The member (``CompressionDictionaries``) exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.CompressionDictionary.cs`, with `Files` holding a dictionary and a page, gets `Use-As-Dictionary` on the dictionary and a `dcz` page for a request naming the dictionary's hash.
- [x] A test in `StartServerToolTests.cs` starts a server with the option in `arguments`, and `get_exchanges` shows `Use-As-Dictionary`.
- [x] `Application/Surl.Api/CLAUDE.md` names the member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

Surl.Api measured 2026-12-12: 100% line, 100% branch, 0 failing members (427). No other library touched; Surl.Mcp.UnitLibrary unchanged. RFC 9842 read raw: section 2.2 (Available-Dictionary), section 5 (dcz header).

## Log

- 2026-12-11: Created.
- 2026-12-11: Amended by ADR-0214 (BL-2668): see the criteria and Context; the ADR is the design.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. SurlServerOptions.CompressionDictionaries composes --compression-dictionary; Use-As-Dictionary and dcz shown through Surl.Api and surl-mcp start_server
