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
completed:
---
# BL-2839 — Serve a named pipe through Surl.Composition and Surl.Api: SurlServerOptions.NamedPipe and BoundNamedPipe (ADR-0217)

## Goal

SurlServerOptions.NamedPipe, SurlServer.BoundNamedPipe, the status line over npipe:////./pipe/<name> and the (45) refusal texts work end to end (ADR-0217 decisions 5, 7, 10).

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [ ] surl and Surl.Api start a listener on a pipe via NamedPipeConnectionListener; BoundUrls keeps the listen URL; the event stream records the client as NamedPipePeer; a test on Windows connects with NamedPipeClientStream.

## Notes

## Log

- 2026-12-11: Created.
