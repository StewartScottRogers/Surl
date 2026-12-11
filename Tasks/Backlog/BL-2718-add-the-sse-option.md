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
completed:
---
# BL-2718 — Add the --sse option

## Goal

`surl --directory site --sse /events=events.txt http://127.0.0.1:8080/` serves `/events` as an event stream from `events.txt`, with the `retry` ADR-0220 allows. The option uses ADR-0220's final name and grammar.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. ADR-0220 (BL-2715) fixes the name, grammar and refusals. BL-2717 built the server side.

Decide from ADR-0220 whether the event file is read at start through `ReadStartFile` or from the content store. If it is a local path, classify it in `CommandLinePathMembers.cs`. The streams go to the HTTP and HTTP/3 registrations with one line each.

## Acceptance criteria

- [ ] `SseOptionTests` covers the valid forms and each refusal (no `=`, a bad path, a duplicate stream path, an unreadable file), with exit codes and texts.
- [ ] With the option, the composed HTTP servers serve the stream. Without it, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [ ] A local path option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
