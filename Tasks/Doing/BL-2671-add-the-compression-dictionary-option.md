---
id: BL-2671
title: Add the --compression-dictionary option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2670]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/CompressionDictionaryOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2671 — Add the --compression-dictionary option

## Goal

`surl --directory site --compression-dictionary "<grammar ADR-0214 fixes>" http://127.0.0.1:8080/` marks the chosen file as a dictionary and answers matching requests with `dcb` or `dcz`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) fixes the name, grammar, categories and refusals. BL-2669 and BL-2670 built the server side.

The option row carries its `OptionHelp` and argument type. The rules go to the HTTP and HTTP/3 registrations with one line each.

## Acceptance criteria

- [ ] `CompressionDictionaryOptionTests` covers the valid forms and each refusal, with its exit code and text.
- [ ] The grammar is ADR-0214 decision 2's: `<path>[;match=..][;match-dest=..][;id=..]`, repeatable to 16, categories `http`, `compression` and `testing`, `-K` line `compression-dictionary`, with exit 2 and `surl: option --compression-dictionary: <reason>` for each refusal it names.
- [ ] With the option, the composed HTTP servers get the dictionary rules. Without it, they get none, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Amended by ADR-0214 (BL-2668): see the criteria and Context; the ADR is the design.
- 2026-12-12: Backlog -> Doing.
