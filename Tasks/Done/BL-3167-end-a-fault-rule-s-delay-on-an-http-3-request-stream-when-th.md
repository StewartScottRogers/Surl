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
completed: 2026-12-30
---
# BL-3167 — End a fault rule's delay on an HTTP/3 request stream when the client resets or stops it

## Goal

A client's `RESET_STREAM` or `STOP_SENDING` on an HTTP/3 request stream ends a fault rule's delay on it.

## Context

`Surl.Http3` gives a request stream no token of its own: the one `Http3RequestStreamServer` hands the handler is cancelled only when the connection ends, fails or is cut off, so a delayed stream the client abandoned is held until then. Found by BL-3094, which fixed HTTP/2. A login delay being served must stay with the exchange (BL-3125, BL-3127).

## Acceptance criteria

- [x] A test resets, and one stops, a delayed HTTP/3 stream and sees its handler end, with a test-side timeout.
- [x] The failed-login delay is unchanged.
- [x] `Measure-CodeQuality.ps1` reports no failing member for each library changed.
- [x] The fast tests pass.

## Notes

Done by BL-3133: the change is all in `Surl.Protocol.Http` (`Http3StreamHold`), and `Http3FaultDelayResetTests` resets and stops a delayed stream and leaves a login delay running.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Satisfied by BL-3133: a client's RESET_STREAM or STOP_SENDING ends the delay
