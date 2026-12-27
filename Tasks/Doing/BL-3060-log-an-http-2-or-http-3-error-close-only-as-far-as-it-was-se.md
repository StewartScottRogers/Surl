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
completed:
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

- [ ] Unit tests show, for HTTP/2 and for HTTP/3, that a connection error on a live connection logs the same text as before, after the frame or close was sent.
- [ ] Unit tests show, for both, that when the connection has already ended the log still gives the reason and code, and does not say that anything was answered or closed.
- [ ] `Measure-CodeQuality.ps1` was run for both libraries and reports 100% line and branch coverage and no failing member.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
