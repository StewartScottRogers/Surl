---
id: BL-2618
title: Add the --add-header option
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2617]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitLibrary/ConfiguredResponseHeaderReader.cs, Application/Surl.Cli.UnitTests/CommandLineParserResponseHeaderTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2618 — Add the --add-header option

## Goal

`surl --add-header "*=Cache-Status: surl; hit" --add-header "/api/*=RateLimit: limit=10, remaining=9, reset=30" http://127.0.0.1:8080/` adds those fields to the matching answers.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 3. ADR-0209 (BL-2616) fixes the name, grammar and refusals. BL-2617 built the server side.

This task does three things:
- adds the option row with its `OptionHelp` and argument type (`OptionArgumentReading<T>`), in the categories ADR-0209 names, so `AiHelpFactsTests.EveryOption_HasAnArgumentTypeAndAllowedValues` passes;
- reads each value into `SurlCommandLine`;
- hands the list to the HTTP and HTTP/3 servers with one line each in `ProtocolServerRegistrations.cs`, through `ComposedProtocolServices` (the `Cookies` member is the model).

The option also works from a `-K` file, as every option does.

Oracle: upstream curl (BL-2621).

## Acceptance criteria

- [x] `CommandLineParserResponseHeaderTests` covers the following, each refusal being `FailedInit` (2) with `surl: option --add-header: <reason>` and no value echoed:
  - a valid item;
  - several items kept in order;
  - an item with no `=`;
  - an empty field name;
  - a reserved field ADR-0209 refuses;
  - a value with CR or LF.
- [x] The parsed list reaches `HttpProtocolServer` and `Http3ProtocolServer` through `ComposedProtocolServices`, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` names the new member.
- [x] The reader refuses with the ADR-0209 decision 5 texts (no `=`/`:`, pattern not `*` or `/...`, bad name, reserved field named, CR/LF/NUL, item too long, more than 64 items); the option is in category `http` only, argument `<field>`, default "no fields added".
- [x] `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option and its reader.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass (the option appears on each of its categories' pages).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Cli.UnitLibrary` and `Surl.Composition.UnitLibrary` stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0209 decided: grammar `<pattern>=<Name>: <value>`, max 64, reserved list and refusal texts in decision 5, category http, reader named ConfiguredResponseHeaderReader.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. surl --add-header works on the command line and in -K files and reaches the HTTP and HTTP/3 servers; Cli and Composition at 100%
