---
id: BL-3126
title: Keep the failed-login delay when a client resets a DNS over HTTPS HTTP/2 stream
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3126 — Keep the failed-login delay when a client resets a DNS over HTTPS HTTP/2 stream

## Goal

Resetting a DNS over HTTPS HTTP/2 stream does not cut a failed login's refusal delay short.

## Context

Security fault: passwords can be guessed faster. `DnsOverHttpsHandler.ServeStreamAsync` passes the stream's token to `AnswerAsync`, which hands it to `IHttpAuthenticationSession.JudgeAsync`, so `RST_STREAM` ends the delay. Judge the login with the exchange's token, as `GrpcStreamHandler` does (BL-3124). Found by BL-3124.

## Acceptance criteria

- [x] A test resets a stream whose login is being refused and shows the delay still runs, with a test-side timeout.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.DnsQuery.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

- The login is judged with the exchange's token (`JudgeLoginAsync`); a reset stream then goes unanswered. Test: DnsOverHttpsLoginRefusalDelayTests (failed before the fix).
- Coverage: 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A reset DNS over HTTPS HTTP/2 stream no longer cuts a failed login's refusal delay short.
