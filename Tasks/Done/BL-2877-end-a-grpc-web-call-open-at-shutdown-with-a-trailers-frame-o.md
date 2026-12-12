---
id: BL-2877
title: End a gRPC-Web call open at shutdown with a trailers frame over HTTP/2
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2758]
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2877 — End a gRPC-Web call open at shutdown with a trailers frame over HTTP/2

## Goal

A gRPC-Web call open at shutdown after its Response-Headers were written ends with an `UNAVAILABLE` `server shutting down` trailers frame in the body over HTTP/2, as ADR-0116 amendment 2 decision 11 and decision 13 (shutdown) describe, instead of `RST_STREAM` `CANCEL`.

## Context

BL-2758 serves gRPC-Web over HTTP/2. At shutdown `Http2RequestStream` cuts every write off and offers only `WriteFarewellTrailersAsync` (a header block) and `WriteFarewellResetAsync`; a trailers frame is `DATA`, which needs a farewell data write that respects (or knowingly skips) the stream's send window. `GrpcResponseWriter.FinishAtShutdownAsync` therefore resets the stream `CANCEL` for a web call that has written headers (`IsTrailersFrameEnd`). Decide how the farewell `DATA` treats an exhausted window (reset `CANCEL` then, as mid-write) and record it in ADR-0116 amendment 2 or a new amendment. Files: `Protocols/Http/Surl.Http2.UnitLibrary/Http2RequestStream.cs`, `GrpcResponseWriter.cs`.

## Acceptance criteria

- [x] `Http2RequestStream` has a farewell `DATA` write on the farewell deadline, with `Surl.Http2.UnitTests` covering it.
- [x] A gRPC-Web call (binary and text) open at shutdown after a reply ends with the `UNAVAILABLE` trailers frame, then the connection's `GOAWAY` (a test); an exhausted window resets the stream `CANCEL` (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A gRPC-Web call open at shutdown after a reply ends with the UNAVAILABLE trailers frame as a last DATA frame then GOAWAY over HTTP/2; no window left resets CANCEL
