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
completed:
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

- [ ] An event file with `id`, `event`, multi-line `data`, `retry` and a comment parses to the expected events, with each line-ending form (tests).
- [ ] Serializing those events gives the event-stream text byte for byte, with one blank line after each event (a test).
- [ ] Resuming after a known `id` yields the events after it, and after an unknown `id` yields what ADR-0220 decides (tests).
- [ ] An event appended while a reader waits is delivered to that reader (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
