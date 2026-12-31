---
id: BL-3094
title: End a fault rule's delay on an HTTP server HTTP/2 stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3094 — End a fault rule's delay on an HTTP server HTTP/2 stream when the client resets it

## Goal

End a fault rule's delay on an HTTP server HTTP/2 stream when the client resets it.

## Context

`Http2StreamAnswerWriter` passes the stream's token to `HttpRequestAnswerer`, but the answerer asks `HttpCommandFaults` with the connection's `ExchangeContext` (`HttpRequestAnswerer.Faults.cs`), so a delay is held until the whole connection ends, even after the client resets the stream. HTTP/3 request streams use the same answerer and have no per-stream reset token; say what was found for them. Found by BL-3093, which fixed the HTTPS proxy. A login delay already being served stays with the exchange.

## Acceptance criteria

- [x] A test resets a delayed stream and sees its handler end, with a test-side timeout.
- [x] The failed-login delay is unchanged.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

- `FindChosenErrorAsync` now holds a delay on the token the request was answered with (`context with { CancellationToken }`); `AnswerChosenErrorAsync` takes that token from the claimed-path handlers and the body-bound upload too. Logins are still judged with the exchange's token (BL-3125). Tests: `Http2FaultDelayResetTests` (4 failed before the fix). Coverage: 0 failing members. Fast suite: 41837 passed, 0 failed, 13 skipped (109 result lines).
- HTTP/3: a request stream's token has no per-stream reset. It is cancelled only when the connection ends, fails or is cut off, so a client's `RESET_STREAM` or `STOP_SENDING` leaves the delay running. With a shutdown grace the delay now runs on into the grace instead of ending when the exchange is cancelled. Follow-up: BL-3167.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Backlog. Overlaps BL-3087 (the HTTP library), so not started yet
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A reset HTTP/2 stream now ends the HTTP server's fault-rule delay.
