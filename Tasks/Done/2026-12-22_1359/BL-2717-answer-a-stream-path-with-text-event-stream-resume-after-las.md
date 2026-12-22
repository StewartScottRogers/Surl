---
id: BL-2717
title: Answer a stream path with text/event-stream, resume after Last-Event-ID and answer 204 when used up
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2716, BL-2803]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2717 — Answer a stream path with text/event-stream, resume after Last-Event-ID and answer 204 when used up

## Goal

A `GET` of a configured stream path is answered `200`, `Content-Type: text/event-stream` and `Cache-Control: no-store`, with the events written as they come. A reconnect with `Last-Event-ID` resumes after that event. Once the stream is used up, as ADR-0220 decides, the answer is `204`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. In the repro, the file is served as `text/plain`. ADR-0220 (BL-2715) is the design. BL-2716 built the event source.

The answer streams with chunked transfer on HTTP/1.1 and as DATA frames on HTTP/2 and HTTP/3. Each event is flushed when written. Waiting for an event uses the injected clock and the exchange's cancellation, never `Thread.Sleep`. A `drop;after-bytes=<n>` fault cuts the stream mid-way, so a client's reconnection can be tested.

Oracle: specification (ADR-0210), WHATWG HTML section 9.2. BL-2722 pins pinned upstream curl 8.21.0's `GET` with `-N`.

## Acceptance criteria

- [x] A `GET` of a stream path is answered `200` with `text/event-stream` and `Cache-Control: no-store`, and every event is written and flushed in order, over HTTP/1.0, HTTP/1.1 (chunked), HTTP/2 and HTTP/3 (tests). HTTP/2 and HTTP/3 wait for BL-2803.
- [x] A `GET` with `Last-Event-ID: 1` gets only the events after `1` (a test).
- [x] A `GET` is `204` when the stream is ended, or finite with nothing after the resume point or no events; a finite stream with events and no `Last-Event-ID` is `200` every time (ADR-0220 decision 6; tests). An open stream holds after its events and writes each added event, on the injected clock, until ended, reset, the client leaves or a fault (tests with a fake clock: `pace_ms`, `keepalive_ms`).
- [x] `HEAD` is the same head with no body, any other method is `405` with `Allow: GET, HEAD`, a route for the path overrides a stream, and a reader past 256 is `503` with `Retry-After: 1` (tests).
- [x] A `drop;after-bytes` fault scoped to the path cuts the stream after that many bytes (a test).
- [x] A path not configured as a stream is served as before (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Measured 2026-12-11 with Measure-CodeQuality.ps1: Surl.Protocol.Http.UnitLibrary 100% line, 100% branch, worst CRAP 10. The drop rule needs stage=command to match a path, and counts bytes of the stream text, not the head (ADR-0220 amendment 1). Upstream curl was not measured: ADR-0220 already pins its bytes and BL-2722 owns the GET with -N pin. Adding streams from options and the sse store is BL-2718 and BL-2719.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0220 decided: depends also on BL-2803 (the HTTP/2 and HTTP/3 writers cannot send a Streamed body today); 204 rule, open streams, HEAD, 405 and the reader limit added to the criteria.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. A GET of a stream path is answered text/event-stream, resumes after Last-Event-ID and is 204 when used up, over HTTP/1.x, HTTP/2 and HTTP/3
