---
id: BL-2720
title: Expose --sse to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2718, BL-2719]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.ServerSentEvents.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2720 — Expose --sse to the in-process hosts

## Goal

A .NET test serves an event stream through the `SurlServerOptions` member ADR-0220 names and adds events with `RunStoreOperationAsync`. An agent does the same through `start_server` and `run_store_operation`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. The C# twin wants "the same stream as a `SurlServerOptions` setting"; the agent twin wants "the opt-in through `arguments` or a field". BL-2718 added the option and BL-2719 the store.

## Acceptance criteria

- [ ] The member exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [ ] A test in `SurlServerTests.ServerSentEvents.cs` opens the stream through the fake listener, reads the first event, adds one with `RunStoreOperationAsync`, reads it, and then ends the stream.
- [ ] A test in `StartServerToolTests.cs` starts a stream with `--sse` in `arguments` (or ADR-0220's field), and `get_exchanges` shows `text/event-stream` and the events.
- [ ] `Application/Surl.Api/CLAUDE.md` names the member.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
