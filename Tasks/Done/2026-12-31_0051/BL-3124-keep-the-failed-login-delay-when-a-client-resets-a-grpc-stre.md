---
id: BL-3124
title: Keep the failed-login delay when a client resets a gRPC stream
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3124 — Keep the failed-login delay when a client resets a gRPC stream

## Goal

Resetting a gRPC stream does not cut a failed login's refusal delay short.

## Context

`GrpcStreamHandler.AuthenticateAsync` hands the call's token to `IHttpAuthenticationSession.JudgeAsync`, so `RST_STREAM` ends the refusal delay and a client can guess passwords faster. Judge the login with the exchange's token, as `Http2ProxyStreamHandler` does (BL-3091). Check the other HTTP/2 and HTTP/3 hosts that pass a stream's token to `JudgeAsync` and file what you find. Found by BL-3096.

## Acceptance criteria

- [x] A test resets a stream whose login is being refused and shows the delay still runs, with a test-side timeout.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Grpc.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

- The login is judged with the exchange's token; a stream reset then ends the call unanswered, noted CANCELLED. Test: GrpcLoginRefusalDelayTests (failed before the fix).
- Coverage: 0 failing members. Fast suite: 41745 passed, 0 failed, 13 skipped (109 projects).
- Audit of stream resets: HTTP server HTTP/2 and DoH HTTP/2 still pass the stream's token and are filed as follow-ups; HTTP/1.1 hosts, WebSocket, RTSP and the proxy judge with the exchange's token. HTTP/3 has no per-stream reset token, but its token is cancelled when the connection closes (filed too).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A reset gRPC stream no longer cuts a failed login's refusal delay short; follow-ups BL-3125, BL-3126, BL-3127 filed.
