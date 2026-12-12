---
id: BL-2694
title: Add the --named-pipe option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2693]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/NamedPipeOptionTests.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2694 — Add the --named-pipe option

## Goal

On Windows, `surl --named-pipe surl-test --directory site http://localhost/` serves HTTP on `\\.\pipe\surl-test`, and the status line names the pipe. The option uses ADR-0217's final name.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8. ADR-0217 (BL-2692) fixes the name, grammar, pairing rules and refusals. BL-2693 built the listener. `--unix-socket` and `UnixSocketCombination` are the model for the option and its pairing with a listen URL. `SurlServerComposition.Start.cs` is where listeners are bound.

## Acceptance criteria

- [ ] `NamedPipeOptionTests` covers the valid forms, pairing with each listen URL kind ADR-0217 allows, and each refusal with its exit code and text, including the one for a platform ADR-0217 refuses.
- [ ] The composition binds the pipe listener for the paired listen URL, and the status line and `BoundUrls` show what ADR-0217 says (a composition test with the fake listener factory).
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the option.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
