---
id: BL-3167
title: End a fault rule's delay on an HTTP/3 request stream when the client resets or stops it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3167 — End a fault rule's delay on an HTTP/3 request stream when the client resets or stops it

## Goal

A client's `RESET_STREAM` or `STOP_SENDING` on an HTTP/3 request stream ends a fault rule's delay on it.

## Context

`Surl.Http3` gives a request stream no token of its own: the one `Http3RequestStreamServer` hands the handler is cancelled only when the connection ends, fails or is cut off, so a delayed stream the client abandoned is held until then. Found by BL-3094, which fixed HTTP/2. A login delay being served must stay with the exchange (BL-3125, BL-3127).

## Acceptance criteria

- [ ] A test resets, and one stops, a delayed HTTP/3 stream and sees its handler end, with a test-side timeout.
- [ ] The failed-login delay is unchanged.
- [ ] `Measure-CodeQuality.ps1` reports no failing member for each library changed.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
