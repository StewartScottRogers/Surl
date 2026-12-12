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
completed: 2026-12-12
---
# BL-2671 — Add the --compression-dictionary option

## Goal

`surl --directory site --compression-dictionary "<grammar ADR-0214 fixes>" http://127.0.0.1:8080/` marks the chosen file as a dictionary and answers matching requests with `dcb` or `dcz`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) fixes the name, grammar, categories and refusals. BL-2669 and BL-2670 built the server side.

The option row carries its `OptionHelp` and argument type. The rules go to the HTTP and HTTP/3 registrations with one line each.

## Acceptance criteria

- [x] `CompressionDictionaryOptionTests` covers the valid forms and each refusal, with its exit code and text.
- [x] The grammar is ADR-0214 decision 2's: `<path>[;match=..][;match-dest=..][;id=..]`, repeatable to 16, categories `http`, `compression` and `testing`, `-K` line `compression-dictionary`, with exit 2 and `surl: option --compression-dictionary: <reason>` for each refusal it names.
- [x] With the option, the composed HTTP servers get the dictionary rules. Without it, they get none, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

- 2026-12-12: Surl.Cli.UnitLibrary does not reference Surl.Protocol.Http, so the Cli reader checks the item's shape and Composition runs CompressionDictionaryRule.TryCreate for the rest (all exit 2). Adds the 'compression' help category, so a compression --aihelp topic with minimal prose and two examples; the http prose stays BL-2673's. The rules are always made for a served http/https instance (empty without the option), as BL-2893 expects; registering the store is BL-2893.

## Log

- 2026-12-11: Created.
- 2026-12-11: Amended by ADR-0214 (BL-2668): see the criteria and Context; the ADR is the design.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --compression-dictionary reads path;match;match-dest;id (16 max, compression/http/testing, -K line) and composes the HTTP and HTTP/3 servers' dictionary rules
