---
id: BL-2647
title: Expose the OTLP receiver to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2646, BL-2645]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.Otlp.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2647 — Expose the OTLP receiver to the in-process hosts

## Goal

A .NET test turns the receiver on through `SurlServerOptions`, posts a trace export, and reads the span back with `RunStoreOperationAsync`. An agent does the same through `start_server` and `run_store_operation`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23 (the agent twin: "the collector is a second surl that only logs the export and refuses it with `401`"). ADR-0212 (BL-2641) names the member and the `start_server` reach. BL-2646 added the option, and BL-2645 the store.

## Acceptance criteria

- [x] The `SurlServerOptions` member ADR-0212 names exists with an XML doc comment, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.Otlp.cs` posts a JSON trace export through the fake listener, gets `200`, waits for the `otlp` store change with `WaitForEventAsync`, and reads the span's trace id back.
- [x] A test in `StartServerToolTests.cs` starts a receiver through `start_server`, and `run_store_operation` reads a posted span.
- [x] `Application/Surl.Api/CLAUDE.md` names the member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.
- [x] `SurlServerOptions.OtlpReceiver` (a `bool`) and `OtlpPathPrefix` (a `string?`) exist, composed as `--otlp-receiver` and `--otlp-path-prefix`; a prefix the option refuses is an `ArgumentException` (tests).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: the members are `OtlpReceiver` (bool) and `OtlpPathPrefix` (string?), `start_server` takes `--otlp-receiver` and `--otlp-path-prefix` through `arguments` with no new tool, and the store is read with the generic store tools.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. SurlServerOptions.OtlpReceiver and OtlpPathPrefix start the OTLP receiver in Surl.Api and via start_server arguments; a posted span is read back from the otlp store
