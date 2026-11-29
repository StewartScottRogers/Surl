---
id: BL-2280
title: Reset the DNS over HTTPS HTTP/2 stream a drop fault drops instead of answering 500
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-11-29
completed: 2026-11-29
---
# BL-2280 — Reset the DNS over HTTPS HTTP/2 stream a drop fault drops instead of answering 500

## Goal

A DNS over HTTPS query on an HTTP/2 stream that a `drop` fault rule drops gets `RST_STREAM` `INTERNAL_ERROR` and no response header block, and the connection carries on.

## Context

Found while working BL-2263 (2026-11-29), by reading the code; nothing was run. `DnsOverHttpsHandler.AnswerQueryAsync` in `Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary` returns an `HttpAnswer` with `DropsExchange` set and a placeholder status `500`. `HttpAnswer.DropsExchange` (`Surl.HttpServing`; ADR-0141, amendment 1) says nothing of such an answer is written: HTTP/2 resets the request's stream. `DnsOverHttpsHandler.ServeStreamAsync` does not read `DropsExchange`, so it writes `:status: 500`. `Surl.Protocol.Http`'s `Http2StreamAnswerWriter.ServeStreamAsync` shows the reset the HTTP server sends. The HTTP/1.1 drop is covered by `DnsQueryDelayDropFaultsTests.AnswerAsync_HttpsQueryUnderADropRule_DropsTheExchangeWithNothingSent`. Stand-in: a test that injects a drop fault sees a dropped query, not a server error.

## Acceptance criteria

- [x] A test serving a DNS over HTTPS query on an HTTP/2 stream under a `drop` rule shows no header block and `RST_STREAM` `INTERNAL_ERROR` on that stream.
- [x] A test shows a second query on the same connection, which no rule matches, is answered `200`.
- [x] `dotnet build Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- `DnsOverHttpsHandler.ServeStreamAsync` now reads `HttpAnswer.DropsExchange` and resets the stream with `INTERNAL_ERROR`, after the `content-length` check, in the same order as `Http2StreamAnswerWriter`.
- One test covers the first two criteria: `DnsQueryDelayDropFaultsTests.ServeStreamAsync_HttpsQueryUnderADropRule_ResetsOnlyThatStreamWithInternalErrorAndAnswersTheNext`. It failed before the fix (one header field on the dropped stream).
- The `/feature` stages were done directly in the lane, with no subagents: the change is one branch that ADR-0141, amendment 1 already decides, so no new ADR.
- 2026-11-29: `dotnet build -warnaserror` 0 warnings, `dotnet format --verify-no-changes` clean, fast tests all passed (DnsQuery: 476 of 476).

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A dropped DNS over HTTPS query on an HTTP/2 stream now gets RST_STREAM INTERNAL_ERROR and no header block; the connection carries on.
