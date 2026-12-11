---
id: BL-2803
title: Send an HttpAnswerBody.Streamed body over HTTP/2 and HTTP/3
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2715]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http2StreamAnswerWriter.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3StreamAnswerWriter.cs, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2803 — Send an HttpAnswerBody.Streamed body over HTTP/2 and HTTP/3

## Goal

`Http2StreamAnswerWriter` and `Http3StreamAnswerWriter` send an `HttpAnswerBody.Streamed` body as it is produced, each piece one flushed `DATA` frame, as `Http1AnswerWriter` sends it as chunks.

## Context

ADR-0220 (BL-2715) decision 3. Today both writers know only `Bytes`, `ContentFile` and `ContentFileParts` and take the body's length first, so no answer of unknown length can be sent over HTTP/2 or HTTP/3; the Server-Sent Events stream of BL-2717 is the first need. The HTTP/1.x contract is in `HttpAnswerBody.Streamed`'s XML comment: the token is the exchange's, the producer's end completes the body (`END_STREAM`), and an exception from the producer ends it as the HTTP/1.x writer does. The answer's fields carry no `Content-Length` (HTTP/2 and HTTP/3 need none).

Oracle: specification (ADR-0210): RFC 9113 section 8.1 (a response is `HEADERS`, `DATA`, then `END_STREAM`) and RFC 9114 section 4.1. Unit tests replay frames through the existing fakes. Never the Curl port.

## Acceptance criteria

- [x] Over HTTP/2, a `Streamed` answer is `HEADERS` with no `content-length`, one `DATA` frame per piece, flushed when handed over, then `END_STREAM` when the producer completes (a test).
- [x] Over HTTP/3, the same with `HEADERS` and `DATA` frames and a clean stream end (a test).
- [x] An empty piece writes nothing, and a producer that throws or is cancelled resets the stream and does not claim a clean end (tests).
- [x] The `HttpAnswerBody.Streamed` XML comment no longer says only the HTTP/1.x writer sends one.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

Over HTTP/2 and HTTP/3 a failed write (stream or connection ended) is rethrown, not counted as the producer failing; only a producer failure resets. Coverage of Surl.Protocol.Http.UnitLibrary: 0 failing members.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Streamed body sent over HTTP/2 and HTTP/3; build clean, fast tests green
