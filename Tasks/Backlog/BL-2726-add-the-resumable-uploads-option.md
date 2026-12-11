---
id: BL-2726
title: Add the --resumable-uploads option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2725]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/ResumableUploadsOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2726 — Add the --resumable-uploads option

## Goal

`surl --directory store --allow-uploads --resumable-uploads http://127.0.0.1:8080/` accepts tus and draft resumable uploads. The option uses the opt-in ADR-0221 decides; if the ADR folds it into another switch, this task adds that switch instead and retitles itself.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13. ADR-0221 (BL-2723) fixes the name, its relation to `--allow-uploads` (a resumable upload is still an upload, so the decision may require it) and its refusals. BL-2724 and BL-2725 built the server side, and here the HTTP and HTTP/3 registrations receive the setting.

## Acceptance criteria

- [ ] `ResumableUploadsOptionTests` covers the option and each refusal ADR-0221 names, with exit codes and texts.
- [ ] With the option, the composed HTTP servers accept resumable uploads. Without it, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
