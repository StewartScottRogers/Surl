---
id: BL-2262
title: Bound the write of the gRPC server's HTTP/2 limit refusals by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2206]
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests]
requirement: NFR-017
created: 2026-11-29
completed:
---
# BL-2262 — Bound the write of the gRPC server's HTTP/2 limit refusals by one second

## Goal

A `RESOURCE_EXHAUSTED` status the gRPC server ends a call with at a size limit is given up on one second after the violation, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2206 (2026-11-29), by reading the code; nothing was run. `GrpcStreamHandler.ServeCallAsync` ends a call refused for `GrpcStatus.MessageLargerThanTheLimit`, `CallLargerThanTheLimit` or `ReplyLargerThanTheLimit` through `GrpcResponseWriter.FinishAsync`, whose writes on `Http2RequestStream` have no deadline, so a client that stops reading or grants no window holds it until `--idle-timeout` or `--max-time`. BL-2206 added `Http2RequestStream.TryWriteLimitRefusalAsync` in `Surl.Http2` for this (ADR-0006 amendment 7): it times the write, sends the `RST_STREAM` `NO_ERROR` of a request still arriving, and abandons the connection when given up; the caller notes that in the exchange log. A status a fault rule chose is no limit's refusal. Check whether a reply already stalled ahead of `ReplyLargerThanTheLimit` is covered, since the deadline counts from the violation and covers bytes queued ahead (ADR-0006 amendment 3). Stand-in: a test with a stalled client sees the exchange end at the deadline.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a message past `--max-message` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] Tests show the same for the call limit and the reply limit.
- [ ] A test shows a fault rule's chosen `RESOURCE_EXHAUSTED` has no write deadline.
- [ ] The existing gRPC tests still send the same bytes and close or keep the connection as before.
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
