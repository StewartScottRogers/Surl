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
completed: 2026-12-12
---
# BL-2720 — Expose --sse to the in-process hosts

## Goal

A .NET test serves an event stream through `SurlServerOptions.EventStreams` (ADR-0220 decision 11) and adds events with `RunStoreOperationAsync`. An agent does the same through `start_server` and `run_store_operation`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. The C# twin wants "the same stream as a `SurlServerOptions` setting"; the agent twin wants "the opt-in through `arguments` or a field". BL-2718 added the option and BL-2719 the store.

## Acceptance criteria

- [x] `SurlServerOptions.EventStreams` (an `IReadOnlyList<SurlSseStream>`, named so because `Surl.Core` has `SurlEventStream`: `Path`, `Events`, `Open`, `RetryMilliseconds`, `KeepAliveMilliseconds`, `PaceMilliseconds`) exists with XML doc comments and is applied as `sse:add_stream` before the first listener accepts, with no 4,096-character seed limit; a refusal is a `SurlServerStartException` and starts nothing (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.ServerSentEvents.cs` opens the stream through the fake listener, reads the first event, adds one with `RunStoreOperationAsync`, reads it, and then ends the stream.
- [x] A test in `StartServerToolTests.cs` starts a stream with `--sse` in `arguments` (or `start_server`'s `event_streams` field, an array of at most 16 with the same fields), and `get_exchanges` shows `text/event-stream` and the events.
- [x] `Application/Surl.Api/CLAUDE.md` names the member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0220 decided: member EventStreams and start_server field event_streams (max 16), applied in process without the seed length limit; criteria adjusted.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Done in code: the item type is SurlSseStream (Surl.Core already owns SurlEventStream); EventStreams applies in process as sse:add_stream with keep_on_reset; start_server takes --sse in arguments, no event_streams field (arguments suffice, criterion 3 allows it). Surl.Api measured 100% line, 100% branch.
- 2026-12-12: Doing -> Done. EventStreams on SurlServerOptions (SurlSseStream), --sse via start_server arguments; Surl.Api 100/100
