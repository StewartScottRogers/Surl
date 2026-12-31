---
id: BL-3091
title: Cut off the HTTPS proxy's HTTP/2 origin waits when the stream or connection ends
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3091 — Cut off the HTTPS proxy's HTTP/2 origin waits when the stream or connection ends

## Goal

A forwarded or tunnelled HTTP/2 stream of the HTTPS proxy stops waiting on its origin as soon as the stream or the connection ends.

## Context

Found while doing BL-3081. `Http2ProxyStreamHandler` waits on the origin (`ConnectAsync`, `ReadResponseHeadAsync`) and on the login gate with `context.CancellationToken`, not the stream token, so a client that resets the stream or connection leaves the handler waiting until the head timeout (without end when that is 0). Since BL-3081 `Http2ConnectionServer` awaits its handlers when the connection fails, so the exchange and its `--max-connections` slot last that long too.

## Acceptance criteria

- [x] A test whose client connection fails with an `IOException` while a forwarded stream waits for the origin response head sees the exchange end and the origin connection closed, with no time advanced.
- [x] A test covers the same for a client `RST_STREAM`.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.HttpProxy.UnitLibrary` reports no failing member and the fast tests pass.

## Notes

- `Http2ProxyStreamHandler` now waits with the stream token for the origin connect, the response head and the login gate. `JudgeAsync` keeps the exchange token on purpose: cutting it on a reset would let a client skip the failed-login delay by resetting the stream.
- The proxy ends a failed `h2` connection without rethrowing the `IOException`, so the test awaits a normal end.
- Coverage 100% line and branch, 0 failing members.
- Not changed: a command-stage fault delay (`ProxyCommandFault.FindAndApplyAsync`) is still held with the exchange token; it is no origin wait.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A forwarded or tunnelled HTTP/2 stream of the HTTPS proxy stops waiting on its origin when the stream or connection ends
