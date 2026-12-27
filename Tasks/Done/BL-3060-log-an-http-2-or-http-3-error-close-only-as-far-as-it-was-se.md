---
id: BL-3060
title: Log an HTTP/2 or HTTP/3 error close only as far as it was sent
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests]
requirement: FR-055
created: 2026-12-27
completed: 2026-12-27
---
# BL-3060 — Log an HTTP/2 or HTTP/3 error close only as far as it was sent

## Goal

When a connection error ends an HTTP/2 or HTTP/3 connection, the log always gives the reason, and claims an answer or a close only when it was sent.

## Context

- BL-3057 fixed the same fault for a cancelled HTTP/3 exchange.
- `Http2ConnectionServer.CloseAsync` writes "<reason>; answered GOAWAY <code> and closed." before it writes the frame. `CloseForLimitAsync` and the cancellation farewell write their notes afterwards.
- `Http3ConnectionServer` writes "<reason>; closed the HTTP/3 connection with <code>." before the close, which does nothing when the connection has already ended.
- The reason is what a person reads the log for, so it must not be lost when the write fails: moving the note after the write is not enough.

## Acceptance criteria

- [x] Unit tests show, for HTTP/2 and for HTTP/3, that a connection error on a live connection logs the same text as before, after the frame or close was sent.
- [x] Unit tests show, for both, that when the connection has already ended the log still gives the reason and code, and does not say that anything was answered or closed.
- [x] `Measure-CodeQuality.ps1` was run for both libraries and reports 100% line and branch coverage and no failing member.

## Notes

- Live connection: the texts are unchanged; HTTP/2 writes its note after the `GOAWAY` and the completion of writes, HTTP/3 after `CONNECTION_CLOSE`.
- HTTP/2, not sent: `<reason>; the connection failed before it was closed with GOAWAY <code>.` (the write threw `IOException`), or `<reason>; the exchange was cancelled before it was closed with GOAWAY <code>.`
- HTTP/3, connection ended: `<reason>; the connection ended before the server could close it with <code>.`
- HTTP/3 narrow window left, without a change in `Surl.Quic`: `CloseAsync` does not say whether it sent. A connection that QUIC has closed but whose `Ended` is not yet cancelled, or that ends between the server's look at `Ended` and the close, is still noted as closed.
- Not changed: an HTTP/2 limit close cut off by the exchange's cancellation still notes only the farewell (`Http2LimitCloseDeadlineTests.ServeAsync_ShutdownWhileTheLimitGoAwayIsStalled_ThrowsAfterTheFarewellDeadline` pins that).

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. An HTTP/2 or HTTP/3 connection error always logs its reason, and claims an answer or a close only when it was sent.
