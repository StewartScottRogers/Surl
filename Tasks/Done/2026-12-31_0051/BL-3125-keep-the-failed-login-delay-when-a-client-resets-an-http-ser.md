---
id: BL-3125
title: Keep the failed-login delay when a client resets an HTTP server HTTP/2 stream
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3125 — Keep the failed-login delay when a client resets an HTTP server HTTP/2 stream

## Goal

Resetting an HTTP/2 stream of the HTTP server does not cut a failed login's refusal delay short.

## Context

Security fault: passwords can be guessed faster. `Http2StreamAnswerWriter` passes the stream's token to `HttpRequestAnswerer.AnswerAsync`, which hands it to `IHttpAuthenticationSession.JudgeAsync` (`HttpRequestAnswerer.cs`, and the DPoP and OpenID sessions pass it on) and to `JudgeBodyAsync` (`HttpRequestAnswerer.cs`, `HttpRequestAnswerer.Uploads.cs`), so `RST_STREAM` ends the delay. Judge logins with the exchange's token, as `Http2ProxyStreamHandler` (BL-3091) and `GrpcStreamHandler` (BL-3124) do, then end the reset stream unanswered. Found by BL-3124.

## Acceptance criteria

- [x] A test resets a stream whose login is being refused and shows the delay still runs, with a test-side timeout.
- [x] The same holds for a login checked against the request body.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

- `HttpRequestAnswerer` judges every login, body-bound ones included, with the exchange's token; a reset stream then goes unanswered. Tests: Http2LoginRefusalDelayTests (7 failed before the fix). This also covers the HTTP server's part of BL-3127 (HTTP/3), untested there.
- A connection error now sends GOAWAY once a pending login is judged. Six Http2ConnectionServerTests that relied on a reset ending a stalled login now stall in a test stream handler.
- Command-stage fault delays are unchanged. Coverage: 0 failing members. Fast suite: 41826 passed, 0 failed, 13 skipped (109 projects).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A reset HTTP/2 stream no longer cuts the HTTP server's failed-login delay short, body-bound logins included.
