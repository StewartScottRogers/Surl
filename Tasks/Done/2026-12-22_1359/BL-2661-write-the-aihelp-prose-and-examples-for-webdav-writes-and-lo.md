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
completed: 2026-12-12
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

- [x] The prose names each method, its precondition and its main answers, including `423` and `507`.
- [x] One example serves writable WebDAV, with the `curl -X MKCOL` and `curl -X MOVE` lines.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

- http topic: the WebDAV paragraph now reads true of the code (Allow and DAV under --allow-uploads) and a new paragraph covers each write method, its precondition and answers (incl. 423, 507), lock timeouts, shared content store and the webdav store. Two new examples: writable WebDAV (curl -T, -X MKCOL, -X MOVE -H Destination) and a LOCK with Timeout then PUT. Curl lines use generic options (-X, -H, -T, --data-binary); no WebDAV request was pinned yet by BL-2662 when written, so they are not yet pinned byte-for-byte.
- Surl.Cli.Help.UnitLibrary measured 100% line, 100% branch.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; prose goes in the http topic; depends also on BL-2786.
- 2026-12-11: Depends also on BL-2821, BL-2855, BL-2858 and BL-2859, which hand MKCOL, DELETE, PUT under locks, LOCK, UNLOCK, PROPPATCH, COPY and MOVE to the HTTP server; the prose describes what the server answers once they land.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. WebDAV writes and locks are described in the http topic and two runnable examples added
