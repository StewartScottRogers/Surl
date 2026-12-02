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
completed: 2026-11-29
---
# BL-2262 — Bound the write of the gRPC server's HTTP/2 limit refusals by one second

## Goal

A `RESOURCE_EXHAUSTED` status the gRPC server ends a call with at a size limit is given up on one second after the violation, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2206 (2026-11-29), by reading the code; nothing was run. `GrpcStreamHandler.ServeCallAsync` ends a call refused for `GrpcStatus.MessageLargerThanTheLimit`, `CallLargerThanTheLimit` or `ReplyLargerThanTheLimit` through `GrpcResponseWriter.FinishAsync`, whose writes on `Http2RequestStream` have no deadline, so a client that stops reading or grants no window holds it until `--idle-timeout` or `--max-time`. BL-2206 added `Http2RequestStream.TryWriteLimitRefusalAsync` in `Surl.Http2` for this (ADR-0006 amendment 7): it times the write, sends the `RST_STREAM` `NO_ERROR` of a request still arriving, and abandons the connection when given up; the caller notes that in the exchange log. A status a fault rule chose is no limit's refusal. Check whether a reply already stalled ahead of `ReplyLargerThanTheLimit` is covered, since the deadline counts from the violation and covers bytes queued ahead (ADR-0006 amendment 3). Stand-in: a test with a stalled client sees the exchange end at the deadline.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a message past `--max-message` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] Tests show the same for the call limit and the reply limit.
- [x] A test shows a fault rule's chosen `RESOURCE_EXHAUSTED` has no write deadline.
- [x] The existing gRPC tests still send the same bytes and close or keep the connection as before.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Delivered in the lane's own session, without the `/feature` stage agents: the change is one branch in one library, to save tokens. Tests first: the three deadline tests failed (timed out) before the change.
- Which statuses have the deadline: `GrpcStatus.IsSizeLimitRefusal` is true only for the very instances `MessageLargerThanTheLimit`, `CallLargerThanTheLimit` and `ReplyLargerThanTheLimit` (reference equality). A fault rule's or an Echo request's status with the same code and text is a different instance, so it has none (ADR-0006 amendment 7 decision 3). A flag in the record's value was rejected: it would stop such a status equalling the static member.
- No ADR: ADR-0006 amendment 7 already decides the behaviour and names `TryWriteLimitRefusalAsync` as the way another server gets it. No byte sent changed.
- A reply stalled ahead of `ReplyLargerThanTheLimit` (read from the code, no test): the built-in `Collect`, the only method that returns it, writes no reply first, so nothing of this stream's is queued ahead. Another method's awaited `WriteReplyAsync` finishes before it can return the status; while it is stalled there is no violation yet, so `--idle-timeout` and `--max-time` bound it. Another stream's bytes ahead on the shared frame writer are inside the second, since the wait in `TryWriteLimitRefusalAsync` covers it. A method that returned the status without awaiting its reply is misuse, recorded as a rule in the library's `CLAUDE.md`.
- `Surl.Extended.Protocol.Grpc.UnitTests` compiles in `Surl.Http2.UnitTests/StalledWriteConnection.cs` by link (that project is not changed).
- Verified: `dotnet build` 0 warnings; fast tests all passed (gRPC 249); the gRPC library 100% line and branch coverage; `dotnet format --verify-no-changes` on both projects exit 0.
- Follow-up filed: BL-2276 (other calls on a connection the server ends are logged `CANCELLED by the client`).

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A gRPC size limit's RESOURCE_EXHAUSTED not written within one second is noted and closes the connection without an abort
