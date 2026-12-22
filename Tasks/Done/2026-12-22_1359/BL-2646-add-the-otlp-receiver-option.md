---
id: BL-2646
title: Add the --otlp-receiver option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2644]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/OtlpReceiverOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2646 — Add the --otlp-receiver option

## Goal

`surl --allow-anonymous --otlp-receiver http://127.0.0.1:4318/` answers OTLP/HTTP exports. `--otlp-receiver` is a flag and `--otlp-path-prefix` sets a base path (ADR-0212 decision 2).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23. ADR-0212 (BL-2641) fixes the name, grammar, categories and refusals. If it renamed the option, use its name and note it. BL-2644 built the server side.

The option row carries its `OptionHelp` and argument type. The receiver is wired into the HTTP and HTTP/3 server registrations with one line each, through `ComposedProtocolServices`, and one receiver is shared by every HTTP version on the instance.

## Acceptance criteria

- [x] `OtlpReceiverOptionTests` covers the valid forms and each refusal, with its exit code and `surl: option --otlp-receiver: <reason>` text.
- [x] With the option, the composed HTTP servers share one receiver whose sink is the `otlp` store (once BL-2645 lands; until then the sink is a no-op, which the CLAUDE.md entry states). Without it, there is no receiver.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` name the option and member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.
- [x] `--otlp-receiver` is a flag with no argument; `--otlp-path-prefix <path>` starts with `/`, has no `?`, `#`, `..`, `%` or trailing `/` (one is dropped), is at most 128 bytes, and needs the flag; each refusal is exit 2 with `surl: option <name>: <reason>` (`OtlpReceiverOptionTests`).
- [x] `--otlp-receiver` without an `http://` or `https://` listen URL is refused (`needs an HTTP listen URL`); the options are in categories `http` and `testing` and readable from a `-K` file.

## Notes

- Option names kept from ADR-0212: `--otlp-receiver` (negatable flag) and `--otlp-path-prefix <path>`, categories `http` and `testing`. Refusals read `option <name>: <reason>` (exit 2, try-help line). Split the merged `Flag("dpop-required"` line in `CommandLineOptions.cs`. The `http` `--aihelp` prose and example are BL-2648's. Measured with `Measure-CodeQuality.ps1`: `Surl.Cli.UnitLibrary` 100% line, 100% branch; `Surl.Composition.UnitLibrary` 100% line, 100% branch, 0 failing members.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: the option is a flag (the listen URL is the usual positional one) with a separate `--otlp-path-prefix`; no warning is written; see decision 2.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --otlp-receiver and --otlp-path-prefix added: CLI options, refusals, one receiver shared by HTTP/1.x, HTTP/2, HTTP/3 and the otlp store; 100% line and branch on Surl.Cli and Surl.Composition
