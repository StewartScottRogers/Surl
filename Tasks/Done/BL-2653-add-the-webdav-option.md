---
id: BL-2653
title: Add the --webdav option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2652]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/WebDavOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2653 — Add the --webdav option

## Goal

`surl --directory site --allow-anonymous --webdav http://127.0.0.1:8080/` answers `PROPFIND` on the served folder. The option uses ADR-0213's final name.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 14 suggests `--webdav`. ADR-0213 (BL-2650) fixes the name, grammar, categories, and whether it is a loosening that warns. BL-2652 built the server side.

The option row carries its `OptionHelp` and argument type, and it is wired into the HTTP and HTTP/3 registrations with one line each.

## Acceptance criteria

- [x] `WebDavOptionTests` covers the option given, given twice, and negated, if ADR-0213 makes it negatable.
- [x] With the option, the composed HTTP servers answer WebDAV methods. Without it, they do not. `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.
- [x] Given without `--list-directories`, `--webdav` writes the constant warning of ADR-0213 decision 3 to standard error on start (a test).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; --webdav is a flag, not negatable, in categories http, testing and security, with a -K line; it warns on standard error when given without --list-directories, because PROPFIND Depth 1 then lists folders GET would not.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. --webdav added, composed into the HTTP and HTTP/3 servers, warns without --list-directories; Api and Mcp follow in BL-2654
