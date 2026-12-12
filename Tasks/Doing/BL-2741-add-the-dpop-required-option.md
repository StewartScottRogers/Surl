---
id: BL-2741
title: Add the --dpop-required option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2740]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/DpopRequiredOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2741 — Add the --dpop-required option

## Goal

`surl --directory site --cert server.pem --key server.key --user :t0ken --dpop-required https://127.0.0.1:8080/` takes `t0ken` only with a valid DPoP proof. The nonce form ADR-0223 decides demands a server nonce. The option uses ADR-0223's final name and grammar.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17. ADR-0223 (BL-2738) fixes the name, grammar and refusals (for example, without any token configured). BL-2740 built the server side, and here the HTTP and HTTP/3 registrations receive it.

## Acceptance criteria

- [ ] `DpopRequiredOptionTests` covers each form and each refusal ADR-0223 names, with exit codes and texts.
- [ ] With the option, the composed HTTP servers require DPoP. Without it, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
