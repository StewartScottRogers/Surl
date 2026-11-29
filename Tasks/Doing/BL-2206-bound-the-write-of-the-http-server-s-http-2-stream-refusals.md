---
id: BL-2206
title: Bound the write of the HTTP server's HTTP/2 stream refusals by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2191]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2206 — Bound the write of the HTTP server's HTTP/2 stream refusals by one second

## Goal

A limit's refusal the HTTP server writes on an HTTP/2 stream is given up on one second after the violation, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2192 (2026-11-28), by reading the code; nothing was run. `Http2StreamAnswerWriter.WriteAsync` in `Protocols/Http/Surl.Protocol.Http.UnitLibrary` writes every answer, `HttpAnswer.IsRefusal` ones included, through `Http2RequestStream`, whose writes take no token, so a client that stops reading or grants no window holds a refusal until `--idle-timeout` or `--max-time`. The one-second deadline (ADR-0006 section 5 and amendment 3) is applied only by `Surl.HttpServing`'s `Http1AnswerWriter`. BL-2192 bounded the proxy's stream answers without changing `Surl.Http2`: see `LimitAnswerWriteDeadline`, `NoWritesOnceAbandonedConnection` and `HttpProxyExchange.ServeHttp2StreamsAsync` in `Surl.Protocol.HttpProxy.UnitLibrary`. Protocol libraries may not reference each other, so a shared form of it belongs in `Surl.Http2.UnitLibrary` (BL-2191 changes that library first; add it to `touches` if used). `Surl.Extended.Protocol.Grpc`'s and `DnsQuery`'s stream handlers also write on `Http2RequestStream`; file a task for each of their limit refusals found unbounded. HTTP/3 is BL-2188's. BL-2189 re-states NFR-017 and should wait for this task. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a `413` refusal on an HTTP/2 stream ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows the same for a client whose flow-control window never lets the refusal's `DATA` be sent.
- [ ] The existing HTTP/2 tests still send the same bytes and close or keep the connection as before.
- [ ] `dotnet build Protocols/Http/Surl.Protocol.Http.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
