---
id: BL-2692
title: Decide how surl listens on a Windows named pipe
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2692 — Decide how surl listens on a Windows named pipe

## Goal

ADR-0217 decides the option that serves a stream protocol (HTTP first) on a Windows named pipe instead of a TCP port, as `--unix-socket` serves one on a Unix domain socket.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8. Waiting on it: `npipe-fetch-over-a-named-pipe`, with its C# twin (an in-process `Surl.Api` server on a pipe) and its agent twin (`start_server` on a pipe).

What exists: `--unix-socket` (`UnixSocketCombination` in `Surl.Cli`; `UnixSocketConnectionListener` and `UnixSocketBindRules` in `Surl.Networking`). That is the model.

Oracle: specification (ADR-0210). Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has `--unix-socket` and `--abstract-unix-socket` but no named-pipe option, so the pipe transport is the Curl port's. The transport is judged by Microsoft's named pipe documentation (`CreateNamedPipe`, `\\.\pipe\<name>`). The HTTP carried on it is the HTTP server's, already pinned against upstream curl over TCP.

## Acceptance criteria

- [x] `ADR-0217-surl-listens-on-a-windows-named-pipe.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the option's name and grammar (planning name `--named-pipe <name>`);
  - which listen URLs it pairs with;
  - its refusals (a name in use; any OS other than Windows, with the exit code and text);
  - the pipe's security descriptor: current user only, as secure by default requires;
  - how many instances of the pipe are served at once (ADR-0006's connection limits).
- [x] The ADR states what `BoundUrls` and the status line show for a pipe, and what a client is recorded as in the event stream (the client address of an exchange).
- [x] The ADR states what happens on Linux and macOS, where .NET's `NamedPipeServerStream` is a Unix domain socket. It decides whether that is allowed or refused, with the reason.
- [x] The ADR names the `SurlServerOptions` member, `start_server`'s reach (and that a pipe counts as local for `StartServerSafetyCheck`), and the `listen-urls` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0210 decision 3: a named pipe is a Surl.Networking transport option, not an extended server; SURL_EXTENSIONS does not affect it and the Curl port is never its client.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0217 decides how surl listens on a Windows named pipe; BL-2836 to BL-2841 filed
