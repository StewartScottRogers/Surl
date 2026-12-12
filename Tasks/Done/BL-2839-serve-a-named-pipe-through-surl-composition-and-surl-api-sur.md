---
id: BL-2839
title: Serve a named pipe through Surl.Composition and Surl.Api: SurlServerOptions.NamedPipe and BoundNamedPipe (ADR-0217)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2837, BL-2838]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServer.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.BindFailures.cs, Foundation/Surl.Output.UnitLibrary/ListenerStatusLine.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2839 — Serve a named pipe through Surl.Composition and Surl.Api: SurlServerOptions.NamedPipe and BoundNamedPipe (ADR-0217)

## Goal

SurlServerOptions.NamedPipe, SurlServer.BoundNamedPipe, the status line over npipe:////./pipe/<name> and the (45) refusal texts work end to end (ADR-0217 decisions 5, 7, 10).

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] surl and Surl.Api start a listener on a pipe via NamedPipeConnectionListener; BoundUrls keeps the listen URL; the event stream records the client as NamedPipePeer; a test on Windows connects with NamedPipeClientStream.

## Notes

Left for this task by BL-2838 (they are true only once the start is wired):
- Until this task lands, `--named-pipe` is read and checked but `Surl.Composition` and the listener factory ignore `ListenUrl.NamedPipe`, so a command line with it listens on TCP. Make the start refuse or serve it.
- Remove the sentence in `AiHelpProse.ListenUrls` ("Starting a listener on the pipe is not yet wired ...") and the "composed by BL-2839" lines in `Surl.Cli.UnitLibrary/CLAUDE.md`.
- Add the `AiHelpExamples` entries ADR-0217 decision 10 asks for: one refused off Windows with exit 45, one showing the `*` name (they need the status line and the bind refusal, so they could not be written truthfully in BL-2838).
- BL-2838 gave `--named-pipe` the help category `surl` only, as `--unix-socket` has (ADR-0217 decision 1 also says `security`; `--unix-socket` is not in it); add `security` for both or neither if wanted.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Served end to end: surl and Surl.Api bind a named pipe on Windows and refuse it with (45) elsewhere; status line, BoundNamedPipe, help corrected, ADR-0217 amendment 2. Coverage 100/100 for Output, Composition, Api, Cli.Help.
