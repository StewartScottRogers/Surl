---
id: BL-2715
title: Decide how the HTTP server serves a Server-Sent Events stream
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0220-the-http-server-serves-a-server-sent-events-stream.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2715 — Decide how the HTTP server serves a Server-Sent Events stream

## Goal

ADR-0220 decides how `surl` serves a path as a `text/event-stream`:
- the events come from a file or from the `sse` store;
- `id` and `retry` are honoured;
- the stream resumes after the event `Last-Event-ID` names;
- the server answers `204` once the events are used up;
- a test can add events and end the stream on cue.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. Waiting on it: `sse-read-a-server-sent-events-stream`, with its C# twin (a `SurlServerOptions` setting) and its agent twin (a `start_server` opt-in; "today a file of event text comes as `text/plain` and `get_exchanges` shows one exchange").

The report suggests `--sse <path>=<file>`, like the book's `sse-server.py`, but the stand-in is no reference.

Oracle: specification (ADR-0210), WHATWG HTML section 9.2 (Server-sent events: the `text/event-stream` format, `id`, `retry`, `data`, `event`, comments, reconnection with `Last-Event-ID`, `204` to stop reconnecting). Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--sse`. It can still `GET` the stream with `-N` and send `Last-Event-ID` with `-H`, and BL-2722 pins that.

## Acceptance criteria

- [x] `ADR-0220-the-http-server-serves-a-server-sent-events-stream.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the option's name and grammar (planning name `--sse <path>=<file>`, with `retry`);
  - the event file's format (the event-stream text itself);
  - whether a stream holds open after its events or closes;
  - the `Last-Event-ID` rule (resume after it; an unknown one restarts);
  - the `204` rule;
  - the HTTP versions served.
- [x] Stand-in: the `sse` store's operations (`add_event` to a stream that is open, `end_stream`, `list_streams`), reset, snapshot and restore, the events published (each event sent, each reconnect), the faults that apply (`drop;after-bytes=<n>` to force a reconnect), and timing on the injected clock.
- [x] The ADR names the `SurlServerOptions` member, `start_server`'s reach and the `http` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0220 decided; dependent tasks adjusted; BL-2802 filed
