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
completed:
---
# BL-3124 — Keep the failed-login delay when a client resets a gRPC stream

## Goal

Resetting a gRPC stream does not cut a failed login's refusal delay short.

## Context

`GrpcStreamHandler.AuthenticateAsync` hands the call's token to `IHttpAuthenticationSession.JudgeAsync`, so `RST_STREAM` ends the refusal delay and a client can guess passwords faster. Judge the login with the exchange's token, as `Http2ProxyStreamHandler` does (BL-3091). Check the other HTTP/2 and HTTP/3 hosts that pass a stream's token to `JudgeAsync` and file what you find. Found by BL-3096.

## Acceptance criteria

- [ ] A test resets a stream whose login is being refused and shows the delay still runs, with a test-side timeout.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Grpc.UnitLibrary` reports no failing member.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
