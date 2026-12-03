---
id: BL-2327
title: Reset an HTTP/3 request stream whose answerer throws instead of leaving it unanswered
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2320]
touches: [Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests, Foundation/Surl.Output.UnitLibrary, Foundation/Surl.Output.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2327 — Reset an HTTP/3 request stream whose answerer throws instead of leaving it unanswered

## Goal

When the request handler of an HTTP/3 request stream throws anything but the cancellation, `Http3ConnectionException` and `Http3StreamAbandonedException` already handled, `Http3ConnectionServer` logs it and ends that stream the way BL-2320's ADR decides (expected: `RESET_STREAM` and `STOP_SENDING` with `H3_INTERNAL_ERROR` (0x0102), RFC 9114 section 8.1), so curl stops waiting and the connection's other streams carry on.

## Context

Audit 2026-12-03, pinned static curl 8.21.0 (`C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe`,
`--http3-only`): a `PUT` whose answerer threw `UnauthorizedAccessException` was never answered and
curl hung. BL-2325 removes that particular throw; any other unexpected exception still hangs.

`Protocols/Http/Surl.Http3.UnitLibrary/Http3ConnectionServer.cs` `RunAsync` (around line 246)
catches `Http3ConnectionException`, `Http3StreamAbandonedException` and cancellation only; any
other exception from a request stream's work faults its task silently. Handle it on the request
stream path (not on the critical control and QPACK streams, whose failures are connection errors
already): note it in the exchange log in the same words `ServingEngine` uses for HTTP/1.1, then reset
the stream with the ADR's code through the QUIC stream API the existing stream resets use.

Stand-in: as BL-2326; the exchange log note is what an observer sees.

## Acceptance criteria

- [ ] An `Http3ConnectionServerTests` test with a handler that throws `InvalidOperationException` before answering shows the request stream reset with the ADR's error code and the connection not closed.
- [ ] A test shows another request on the same connection answered normally after the first one's handler threw.
- [ ] A test shows a throw after the response `HEADERS` frame was sent ends the stream with the same code.
- [ ] The exchange log note names the exception type and message, asserted in a test.
- [ ] `dotnet build Protocols/Http/Surl.Http3.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

curl 8.21.0 with ngtcp2/nghttp3 should end such a transfer with an error (expected 92
`CURLE_HTTP2_STREAM` or 95 `CURLE_HTTP3`); checked from RFC 9114 here, not measured.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: same note and Surl.Output change as BL-2326; once the answer has ended there is no reset, only STOP_SENDING H3_NO_ERROR while the request still arrives (decision 4).
- 2026-12-03: Backlog -> Doing.
