---
id: BL-2972
title: Send no header block or WINDOW_UPDATE on an HTTP/2 stream an RST_STREAM closed
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2972 — Send no header block or WINDOW_UPDATE on an HTTP/2 stream an RST_STREAM closed

## Goal

After an `RST_STREAM` in either direction the server writes no `HEADERS`, `CONTINUATION` or `WINDOW_UPDATE` on that stream.

## Context

Found in BL-2970, which stopped `DATA` only. RFC 9113 section 5.1: an endpoint MUST NOT send frames other than `PRIORITY` on a closed stream. `Http2RequestStream.WriteHeadersAsync` (and the farewell trailers and reset) and `Http2ConnectionServer.ReplenishStreamAsync` do not ask `Http2Stream.IsClosedByRstStream`. A header block must be refused before HPACK encodes it, or the client's dynamic table falls out of step.

## Acceptance criteria

- [x] A no-network test writes response headers and trailers after the client's `RST_STREAM`: no frame follows it on the stream and a later stream's header block still decodes.
- [x] A no-network test reads a request body piece after `RST_STREAM`: no `WINDOW_UPDATE` is written for that stream.

## Notes

- Plan: the header block and the stream WINDOW_UPDATE ask IsClosedByRstStream under the writer's lock, a header block before HPACK encodes it; a refused header write throws OperationCanceledException, as DATA does. The NO_ERROR reset of an answered request counts as closed. ResetAsync and WriteFarewellResetAsync send no second RST_STREAM (WriteFarewellResetAsync did before, on the gRPC-Web farewell for certain and the WebSocket one by race). Reactive RST_STREAM answers to frames a client sends on a reset stream are unchanged (RFC 9113 section 5.4.2 allows them).
- Tests: Http2RstStreamNoHeadersOrWindowUpdateTests, all six failing before the fix. Surl.Http2.UnitLibrary 100% line and branch over the five test projects that run it.
- Log notes written before a response is sent ("answered 200", "accepted") still record the decision, as they already do when a connection ends; only Surl.Http2 changed.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. No HEADERS, CONTINUATION, stream WINDOW_UPDATE or second RST_STREAM is written on an HTTP/2 stream an RST_STREAM closed; a refused header block never reaches HPACK.
