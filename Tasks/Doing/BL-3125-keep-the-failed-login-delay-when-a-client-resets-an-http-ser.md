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
completed:
---
# BL-3125 — Keep the failed-login delay when a client resets an HTTP server HTTP/2 stream

## Goal

Resetting an HTTP/2 stream of the HTTP server does not cut a failed login's refusal delay short.

## Context

Security fault: passwords can be guessed faster. `Http2StreamAnswerWriter` passes the stream's token to `HttpRequestAnswerer.AnswerAsync`, which hands it to `IHttpAuthenticationSession.JudgeAsync` (`HttpRequestAnswerer.cs`, and the DPoP and OpenID sessions pass it on) and to `JudgeBodyAsync` (`HttpRequestAnswerer.cs`, `HttpRequestAnswerer.Uploads.cs`), so `RST_STREAM` ends the delay. Judge logins with the exchange's token, as `Http2ProxyStreamHandler` (BL-3091) and `GrpcStreamHandler` (BL-3124) do, then end the reset stream unanswered. Found by BL-3124.

## Acceptance criteria

- [ ] A test resets a stream whose login is being refused and shows the delay still runs, with a test-side timeout.
- [ ] The same holds for a login checked against the request body.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` reports no failing member.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
