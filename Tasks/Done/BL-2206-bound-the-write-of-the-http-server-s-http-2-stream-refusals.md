---
id: BL-2206
title: Bound the write of the HTTP server's HTTP/2 stream refusals by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2191]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests, Protocols/Http/Surl.HttpServing.UnitLibrary, Documentation/Planning/Decisions]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-29
---
# BL-2206 — Bound the write of the HTTP server's HTTP/2 stream refusals by one second

## Goal

A limit's refusal the HTTP server writes on an HTTP/2 stream is given up on one second after the violation, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2192 (2026-11-28), by reading the code; nothing was run. `Http2StreamAnswerWriter.WriteAsync` in `Protocols/Http/Surl.Protocol.Http.UnitLibrary` writes every answer, `HttpAnswer.IsRefusal` ones included, through `Http2RequestStream`, whose writes take no token, so a client that stops reading or grants no window holds a refusal until `--idle-timeout` or `--max-time`. The one-second deadline (ADR-0006 section 5 and amendment 3) is applied only by `Surl.HttpServing`'s `Http1AnswerWriter`. BL-2192 bounded the proxy's stream answers without changing `Surl.Http2`: see `LimitAnswerWriteDeadline`, `NoWritesOnceAbandonedConnection` and `HttpProxyExchange.ServeHttp2StreamsAsync` in `Surl.Protocol.HttpProxy.UnitLibrary`. Protocol libraries may not reference each other, so a shared form of it belongs in `Surl.Http2.UnitLibrary` (BL-2191 changes that library first; add it to `touches` if used). `Surl.Extended.Protocol.Grpc`'s and `DnsQuery`'s stream handlers also write on `Http2RequestStream`; file a task for each of their limit refusals found unbounded. HTTP/3 is BL-2188's. BL-2189 re-states NFR-017 and should wait for this task. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a `413` refusal on an HTTP/2 stream ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same for a client whose flow-control window never lets the refusal's `DATA` be sent.
- [x] The existing HTTP/2 tests still send the same bytes and close or keep the connection as before.
- [x] `dotnet build Protocols/Http/Surl.Protocol.Http.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Plan: the deadline and the close live in `Surl.Http2` (`Http2RequestStream.TryWriteLimitRefusalAsync`;
  `Http2ConnectionServer` abandons the connection), so BL-2257 and BL-2258 reuse them. The HTTP answerer marks its
  size-limit `413`s `AsksForWriteDeadline`, and `Http2StreamAnswerWriter` writes those through it.
- Decided (ADR-0006 amendment 7): a missed deadline closes the whole connection with nothing more written, no
  `GOAWAY`; the deadline covers the `RST_STREAM` `NO_ERROR` of a request still arriving; the `413` of an
  `out-of-space` fault rule has it, a fault rule's chosen `413` and refusals that are no limit's (`401`, `403`,
  `405`) do not. The planning, test and implementation stages were done in the session, review by `code-reviewer`.
- Touches widened to `Surl.Http2` and its tests (the shared form the Context names), `Surl.HttpServing`
  (`HttpAnswer`'s and `CLAUDE.md`'s statement that only HTTP/1.x reads `AsksForWriteDeadline` became false) and
  `Documentation/Planning/Decisions` (the amendment). No task in `Doing` named any of them. The HTTP proxy keeps its
  own equivalent and is unchanged.
- Failing test first: the three stalled-`413` tests and the two `AsksForWriteDeadline` assertions failed on the
  unchanged production code.
- Review: fixed a second refusal given up on at the same moment writing its `RST_STREAM` after the abandonment, and
  a connection error's log note being lost when the exchange is cancelled during its close. Left as is: when a
  refusal's deadline passes during a connection error's close, only the refusal's note is logged.
- No byte surl sends changed, so no upstream curl measurement was needed.
- Filed BL-2257 (gRPC limit statuses) and BL-2258 (DNS over HTTPS `413`), both found unbounded by reading, and
  added them and this task to BL-2189's `depends-on`.
- Integration run of the HTTP/2 and upload-limit conformance tests: 34 passed, 2 skipped, 1 failed,
  `CurlPortBesideUpstreamCurlOverHttp2Tests.GetWithDigest_PriorKnowledge_IsServedOverHttp2` (the Curl port's extra
  `RST_STREAM`, unlisted for win-x64). It fails the same way on an unchanged copy of `2bb201ff7`; filed BL-2259.
- Verified 2026-11-29: solution build 0 warnings, `dotnet format --verify-no-changes` clean, fast tests 31323 passed,
  0 failed, 3 skipped; `Surl.Http2`, `Surl.HttpServing` and `Surl.Protocol.Http` 100% line and branch, 0 failing
  members.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The HTTP server gives up an HTTP/2 stream's size-limit 413 one second after the violation and closes the connection without an abort
