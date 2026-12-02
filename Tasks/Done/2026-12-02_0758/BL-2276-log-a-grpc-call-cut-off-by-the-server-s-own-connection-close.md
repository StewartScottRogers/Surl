---
id: BL-2276
title: Log a gRPC call cut off by the server's own connection close as such, not as cancelled by the client
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2262]
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests, Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: none
created: 2026-11-29
completed: 2026-12-02
---
# BL-2276 — Log a gRPC call cut off by the server's own connection close as such, not as cancelled by the client

## Goal

The exchange log never says `CANCELLED by the client` of a gRPC call that the server cut off by ending its connection.

## Context

Found while working BL-2262 (2026-11-29), by reading the code; nothing was run. `GrpcStreamHandler.ServeCallAsync` logs `gRPC call <path> CANCELLED by the client.` whenever the stream's token is cancelled and the exchange is not. `Http2ConnectionServer` in `Surl.Http2` also cancels that token when it ends the connection itself: a connection error answered with `GOAWAY` (`EndAsync` resets every stream), and a connection abandoned because another stream's limit refusal missed its write deadline (`AbandonAsync`; ADR-0006 amendment 7). `Http2RequestStream` gives a handler no way to tell these from a client's `RST_STREAM` or close. Stand-in: a test asserting on the log must not be told the client cancelled a call the server dropped.

## Acceptance criteria

- [x] A test shows a second open call on a connection abandoned for another call's unwritten limit refusal is logged without `by the client`.
- [x] A test shows the same for a connection the server ends with `GOAWAY` for a connection error.
- [x] The existing tests that expect `CANCELLED by the client.` for a client's reset or close still pass.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

Decided by Claude under Stewart's delegation: `Http2RequestStream.IsConnectionEndedByServer` is set by `Http2ConnectionServer` on `AbandonAsync` and on a connection error in `EndAsync` (never for a client close). The gRPC handler then logs `CANCELLED by the server ending the connection.`; a client reset or close still logs `CANCELLED by the client.`

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Server-ended connections are logged as such
