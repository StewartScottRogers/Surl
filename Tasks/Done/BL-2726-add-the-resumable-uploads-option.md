---
id: BL-2726
title: Add the --resumable-uploads option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2725, BL-2814]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/ResumableUploadsOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2726 — Add the --resumable-uploads option

## Goal

`surl --directory store --allow-uploads --resumable-uploads http://127.0.0.1:8080/` accepts tus and draft resumable uploads. The option is `--resumable-uploads` (ADR-0221 decision 2), refused without `--allow-uploads`, plus `--resumable-upload-lifetime <seconds>` (1 to 604800, default 3600, needs `--resumable-uploads`).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13. ADR-0221 (BL-2723) fixes the name, its relation to `--allow-uploads` (a resumable upload is still an upload, so the decision may require it) and its refusals. BL-2724 and BL-2725 built the server side, and here the HTTP and HTTP/3 registrations receive the setting.

## Acceptance criteria

- [x] `ResumableUploadsOptionTests` covers both options, the `-K` lines and the refusals `option resumable-uploads: needs --allow-uploads` and `option resumable-upload-lifetime: needs --resumable-uploads`, with exit codes and texts.
- [x] The `uploads` store is registered when the option is on (BL-2814).
- [x] With the option, the composed HTTP servers accept resumable uploads. Without it, nothing changes, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 decided: separate opt-in needing --allow-uploads, plus a lifetime option; criteria and depends-on (BL-2814) adjusted.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Options --resumable-uploads and --resumable-upload-lifetime added; Cli and Composition 100/100
