---
id: BL-2716
title: Read an event file and write text/event-stream events (WHATWG HTML section 9.2)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2715]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2716 — Read an event file and write text/event-stream events (WHATWG HTML section 9.2)

## Goal

`Surl.Protocol.Http` has a type that does four things:
- parses an event file into events (`id`, `event`, `data` lines, `retry`, comments);
- serializes events as `text/event-stream` UTF-8;
- finds where to resume after a given `Last-Event-ID`;
- accepts events appended while a stream is open.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. ADR-0220 (BL-2715) is the design. BL-2717 answers requests with it.

Oracle: specification (ADR-0210): WHATWG HTML section 9.2.6 (parsing an event stream: line endings CRLF, LF or CR; field names; a leading space removed; `retry` digits only; an `id` with NULL ignored) and 9.2.7 (authoring notes). Test text is written from the section's examples.

## Acceptance criteria

- [x] An event file with `id`, `event`, multi-line `data`, `retry` and a comment parses to the expected events and comment items, with each line-ending form and a leading byte order mark (tests). The last `retry` becomes the stream's `retry_ms` and is written once at the head of every response (ADR-0220 decision 2).
- [x] A file is refused, naming the cause and not its text, when the last block has no blank line after it, a `retry` is not digits or is past 3,600,000, it holds more than 10,000 events and comment items or a `data` of more than 64 KiB, or it is past 1 MiB (tests).
- [x] Serializing those events gives the event-stream text byte for byte, with one blank line after each event (a test).
- [x] Resuming after a known `id` yields the items after its newest event, and an unknown, empty or absent `id` restarts from the first item (ADR-0220 decision 5; tests). The types are `ServerSentEventStreams`, `ServerSentEventFile` and `ServerSentEvent` in `Surl.Protocol.Http.UnitLibrary`; no new library.
- [x] An event appended while a reader waits is delivered to that reader (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0220 decided: the type is in Surl.Protocol.Http (no new library); a file's last block must end in a blank line; retry is hoisted to every response's head; criteria adjusted.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ServerSentEvent, ServerSentEventFile, ServerSentEventStream and ServerSentEventStreams built; library at 100 percent coverage
