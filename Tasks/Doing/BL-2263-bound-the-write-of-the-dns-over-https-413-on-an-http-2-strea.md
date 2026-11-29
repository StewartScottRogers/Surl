---
id: BL-2263
title: Bound the write of the DNS over HTTPS 413 on an HTTP/2 stream by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2206]
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: NFR-017
created: 2026-11-29
completed:
---
# BL-2263 — Bound the write of the DNS over HTTPS 413 on an HTTP/2 stream by one second

## Goal

The `413` the DNS over HTTPS handler answers a query past its length limit with on an HTTP/2 stream is given up on one second after the violation, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2206 (2026-11-29), by reading the code; nothing was run. `DnsOverHttpsHandler.ServeStreamAsync` in `Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary` writes every answer, the `413` of `AnswerPostAsync` and `ReadAndAnswerAsync` included, through `Http2RequestStream` writes that have no deadline. BL-2206 added `Http2RequestStream.TryWriteLimitRefusalAsync` in `Surl.Http2` for this (ADR-0006 amendment 7): it times the write, sends the `RST_STREAM` `NO_ERROR` of a request still arriving, and abandons the connection when given up; the caller notes that in the exchange log. A fault rule's chosen error is no limit's refusal. The HTTP/1.1 `413` is already bounded by `Surl.HttpServing`. Stand-in: a test with a stalled client sees the exchange end at the deadline.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a `413` on an HTTP/2 stream ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows the same for a client whose flow-control window never lets the `413`'s `DATA` be sent, or Notes records that this `413` has no body.
- [ ] The existing DNS over HTTPS tests still send the same bytes and close or keep the connection as before.
- [ ] `dotnet build Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
