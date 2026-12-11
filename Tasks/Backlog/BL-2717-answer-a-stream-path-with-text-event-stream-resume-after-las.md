---
id: BL-2717
title: Answer a stream path with text/event-stream, resume after Last-Event-ID and answer 204 when used up
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2716]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2717 — Answer a stream path with text/event-stream, resume after Last-Event-ID and answer 204 when used up

## Goal

A `GET` of a configured stream path is answered `200`, `Content-Type: text/event-stream` and `Cache-Control: no-store`, with the events written as they come. A reconnect with `Last-Event-ID` resumes after that event. Once the stream is used up, as ADR-0220 decides, the answer is `204`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. In the repro, the file is served as `text/plain`. ADR-0220 (BL-2715) is the design. BL-2716 built the event source.

The answer streams with chunked transfer on HTTP/1.1 and as DATA frames on HTTP/2 and HTTP/3. Each event is flushed when written. Waiting for an event uses the injected clock and the exchange's cancellation, never `Thread.Sleep`. A `drop;after-bytes=<n>` fault cuts the stream mid-way, so a client's reconnection can be tested.

Oracle: specification (ADR-0210), WHATWG HTML section 9.2. BL-2722 pins pinned upstream curl 8.21.0's `GET` with `-N`.

## Acceptance criteria

- [ ] A `GET` of a stream path is answered `200` with `text/event-stream`, and every event is written and flushed in order, over HTTP/1.1 (chunked), HTTP/2 and HTTP/3 (tests).
- [ ] A `GET` with `Last-Event-ID: 1` gets only the events after `1` (a test).
- [ ] After the stream ends as ADR-0220 decides, a further `GET` is `204` (a test).
- [ ] A `drop;after-bytes` fault scoped to the path cuts the stream after that many bytes (a test).
- [ ] A path not configured as a stream is served as before (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
