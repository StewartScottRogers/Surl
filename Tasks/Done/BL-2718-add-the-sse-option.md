---
id: BL-2718
title: Add the --sse option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2717]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/SseOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2718 — Add the --sse option

## Goal

`surl --directory site --sse /events=events.txt http://127.0.0.1:8080/` serves `/events` as an event stream from `events.txt`, with its `retry:` line (`--sse` has no `retry` argument). The option is `--sse <path>=<file>` (ADR-0220 decision 11).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. ADR-0220 (BL-2715) fixes the name, grammar and refusals. BL-2717 built the server side.

ADR-0220 decides: the file is read once at start through `ReadStartFile`, its text goes to `sse:add_stream` as a finite stream, and its path is classified in `CommandLinePathMembers.cs`. The streams go to the HTTP and HTTP/3 registrations with one line each.

## Acceptance criteria

- [x] `SseOptionTests` covers the valid forms and each refusal (no `=`, a path not starting with `/` or holding `*`, `?`, `#`, a space or a control character, a duplicate stream path, more than 64 options, an unreadable file, and each file refusal of ADR-0220 decision 2), with exit codes and texts.
- [x] With the option, the composed HTTP servers serve the stream. Without it, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] A local path option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0220 decided: grammar --sse <path>=<file>, repeatable 64, categories http and testing, -K line sse; the file is read through ReadStartFile; refusals listed in the criteria.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. --sse <path>=<file> serves a file as an event stream on the HTTP and HTTP/3 servers; none given changes nothing
