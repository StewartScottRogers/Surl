---
id: BL-3057
title: Log an HTTP/3 GOAWAY only when one was sent
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http3.UnitLibrary/Http3ConnectionServer.cs, Protocols/Http/Surl.Http3.UnitTests/Http3ConnectionServerTests.cs]
requirement: FR-055
created: 2026-12-27
completed:
---
# BL-3057 — Log an HTTP/3 GOAWAY only when one was sent

## Goal

The HTTP/3 server's log says it sent `GOAWAY` and closed the connection only when it did.

## Context

`Http3ConnectionServer.EndAsync` writes its "The exchange was cancelled; sent GOAWAY ..." note before it writes the frame, and its own comment says the write throws once the connection has ended. So when the QUIC idle timeout has already discarded the connection, the log claims bytes that were never sent (seen with `--idle-timeout 2`, where both idle clocks run out together, BL-3055, 2026-12-27).

## Acceptance criteria

- [ ] A unit test shows that an exchange cancelled after its QUIC connection was discarded logs no claim that `GOAWAY` was sent.
- [ ] A unit test shows that an exchange cancelled on a live connection still logs the note after the frame is written.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
