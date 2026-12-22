---
id: BL-2775
title: Expose --accept-ch and --vary to the in-process hosts
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2774, BL-2619]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.ClientHints.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2775 — Expose --accept-ch and --vary to the in-process hosts

## Goal

A .NET test sets the client-hint rules with the three `SurlServerOptions` members ADR-0226 decision 12 names (`AcceptClientHints`, `CriticalClientHints`, `ClientHintVariants`, each an `IList<string>`), and an agent passes the options through `start_server`'s `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22 (the agent twin "today ... the same file is served whatever they say"). BL-2774 added the options.

## Acceptance criteria

- [x] The members exist with XML doc comments, each composed as its option, once per item in order, after `ResponseHeaders` and before `Seeds` (a null item is an `ArgumentException`) (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.ClientHints.cs` fetches `/` through the fake listener with and without `Sec-CH-UA-Mobile: ?1` and gets the two files, each with `Vary`.
- [x] A test in `StartServerToolTests.cs` (no `start_server` field is added; the options ride in `arguments`) starts with the options in `arguments`, and `get_exchanges` shows `Accept-CH` and the mobile file served.
- [x] `Application/Surl.Api/CLAUDE.md` names the members.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by BL-2772 (ADR-0226): member names fixed.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. SurlServerOptions.AcceptClientHints, CriticalClientHints and ClientHintVariants compose --accept-ch, --critical-ch and --vary; proven through the fake listener and start_server
