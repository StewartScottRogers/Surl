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
completed: 2026-12-27
---
# BL-3057 — Log an HTTP/3 GOAWAY only when one was sent

## Goal

The HTTP/3 server's log says it sent `GOAWAY` and closed the connection only when it did.

## Context

`Http3ConnectionServer.EndAsync` writes its "The exchange was cancelled; sent GOAWAY ..." note before it writes the frame, and its own comment says the write throws once the connection has ended. So when the QUIC idle timeout has already discarded the connection, the log claims bytes that were never sent (seen with `--idle-timeout 2`, where both idle clocks run out together, BL-3055, 2026-12-27).

## Acceptance criteria

- [x] A unit test shows that an exchange cancelled after its QUIC connection was discarded logs no claim that `GOAWAY` was sent.
- [x] A unit test shows that an exchange cancelled on a live connection still logs the note after the frame is written.

## Notes

- `EndAsync` now writes the `GOAWAY` before it notes it, so a write refused by an ended connection logs nothing.
- After a shutdown grace, a connection that ended during the drain is noted as `sent GOAWAY <id>, and the connection ended before the server could close it`, not as closed by surl.
- HTTP/2 has the same too-early note on its connection-error path only (`Http2ConnectionServer.CloseAsync`); left unchanged.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. The HTTP/3 log notes GOAWAY only once it was sent, and no close of its own when the connection ended during the shutdown grace.
