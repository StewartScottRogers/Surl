---
id: BL-2774
title: Add the --accept-ch, --critical-ch and --vary options
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2773, BL-2618]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/ClientHintOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2774 — Add the --accept-ch, --critical-ch and --vary options

## Goal

`surl --directory site --accept-ch /=Sec-CH-UA-Mobile --vary /=Sec-CH-UA-Mobile:?1=mobile.html http://127.0.0.1:8080/` (ADR-0226 decisions 1, 3 and 6) sends `Accept-CH` and serves `mobile.html` at `/` to a mobile client.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22. ADR-0226 (BL-2772) fixes the names, grammar and refusals. If it decides `Accept-CH` is sent with `--add-header`, this task adds only `--vary` and retitles itself. BL-2773 built the server side. A rule's file is resolved in the served folder, not as a local path, unless ADR-0226 says otherwise.

## Acceptance criteria

- [x] `ClientHintOptionTests` covers the valid forms, repeats, and each refusal (a malformed item, a name that is not a token, a `--critical-ch` hint no `--accept-ch` names, `Authorization` and `Cookie` as a `--vary` field, a file with `..`, a backslash or CR/LF/NUL, the 64 and 32 limits), with exit codes and texts.
- [x] With the options, the composed HTTP servers answer by the rules. Without them, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the options.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

Built in Surl.Cli (ClientHintOptionReader, ConfiguredClientHintHeader and ConfiguredClientHintVariant, three option rows in category http with arguments <hints> and <variant>, shortened so --help http keeps its column) and Surl.Composition (ClientHintHeaders and ClientHintVariants on ComposedProtocolServices, null without the options). Measured 2026-12-12: Surl.Cli.UnitLibrary 100 line, 100 branch; Surl.Composition.UnitLibrary 100, 100. --aihelp prose and examples are BL-2776 (facts are generated and pass).

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by BL-2772 (ADR-0226): three options, not two; refusals pinned in decision 6.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl takes --accept-ch, --critical-ch and --vary and the composed HTTP and HTTP/3 servers answer by them
