---
id: BL-2394
title: Prove the Grpc idle-timeout and max-time GOAWAY with a test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Documentation/Conformance/Extended/Grpc.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2394 — Prove the Grpc idle-timeout and max-time GOAWAY with a test

## Goal

A test proves that the gRPC server's HTTP/2 connection sends GOAWAY (last stream processed, NO_ERROR) before it closes on `--idle-timeout` and on `--max-time`.

## Context

Found by BL-2377 (2026-12-04): row `Grpc:HTTP2-GoAway-1` in `Documentation/Conformance/Extended/Grpc.md` names a shutdown test (`Http2ConnectionServerTests.ServeAsync_Shutdown_SendsGoAwayNamingTheLastStreamAndLetsTheCancellationEscape`) but grep found no test in `Surl.Http2.UnitTests`, `Surl.Protocol.Http.UnitTests` or `Surl.Extended.Protocol.Grpc.UnitTests` for the idle-timeout or max-time close. Start in `Protocols/Http/Surl.Http2.UnitLibrary` and the gRPC server's connection handling to see how those limits end a connection; if the server does not send GOAWAY there, fix it. Use `TimeProvider` fakes, no real waiting.

## Acceptance criteria

- [x] A named test shows an idle connection closed by `--idle-timeout` is preceded by GOAWAY NO_ERROR naming the last stream.
- [x] A named test shows a connection closed by `--max-time` is preceded by GOAWAY NO_ERROR naming the last stream.
- [x] The `Grpc:HTTP2-GoAway-1` row in `Documentation/Conformance/Extended/Grpc.md` names both tests and drops its UNCOVERED note.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Idle-timeout and max-time GOAWAY NO_ERROR proven; Grpc HTTP2-GoAway-1 covered
