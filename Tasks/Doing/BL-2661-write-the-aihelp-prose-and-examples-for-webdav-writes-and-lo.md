---
id: BL-2661
title: Write the --aihelp prose and examples for WebDAV writes and locks
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2655, BL-2658, BL-2659, BL-2660, BL-2786, BL-2821, BL-2855, BL-2858, BL-2859]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2661 — Write the --aihelp prose and examples for WebDAV writes and locks

## Goal

The WebDAV help (the topic BL-2655 used) explains:
- `MKCOL`, `PUT`, `DELETE`, `COPY`, `MOVE`, `PROPPATCH`, `LOCK` and `UNLOCK`;
- that they need `--allow-uploads` and a login;
- how locks time out;
- that writes land in the shared content store.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 25. The methods were built in BL-2657 to BL-2660.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl lines shown are upstream curl's generic options (`-X MKCOL`, `-T`, `-X MOVE -H "Destination: ..."`).

## Acceptance criteria

- [ ] The prose names each method, its precondition and its main answers, including `423` and `507`.
- [ ] One example serves writable WebDAV, with the `curl -X MKCOL` and `curl -X MOVE` lines.
- [ ] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; prose goes in the http topic; depends also on BL-2786.
- 2026-12-11: Depends also on BL-2821, BL-2855, BL-2858 and BL-2859, which hand MKCOL, DELETE, PUT under locks, LOCK, UNLOCK, PROPPATCH, COPY and MOVE to the HTTP server; the prose describes what the server answers once they land.
- 2026-12-12: Backlog -> Doing.
