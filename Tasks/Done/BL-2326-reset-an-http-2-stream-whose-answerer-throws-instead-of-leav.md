---
id: BL-2326
title: Reset an HTTP/2 stream whose answerer throws instead of leaving it unanswered
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2320]
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests, Foundation/Surl.Output.UnitLibrary, Foundation/Surl.Output.UnitTests, Documentation/Planning/Decisions/ADR-0198-a-read-only-file-is-found-by-the-content-store-before-an-upload-and-refused-by-every-protocol.md]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2326 — Reset an HTTP/2 stream whose answerer throws instead of leaving it unanswered

## Goal

When an `IHttp2StreamHandler` throws anything but the cancellation and `IOException` already handled, `Http2ConnectionServer` logs it and ends that stream the way BL-2320's ADR decides (expected: `RST_STREAM` `INTERNAL_ERROR` (0x2), RFC 9113 section 5.4.2), so curl stops waiting and the connection's other streams carry on.

## Context

Audit 2026-12-03, pinned static curl 8.21.0 (`C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe`):
a `PUT` over HTTP/2 whose answerer threw `UnauthorizedAccessException` was never answered and curl
hung until killed. BL-2325 removes that particular throw, but any other unexpected exception still
hangs the client.

`Protocols/Http/Surl.Http2.UnitLibrary/Http2ConnectionServer.cs` `ServeStreamAsync` (around line
546) catches only `OperationCanceledException` when the stream's token is cancelled and
`IOException`; any other exception escapes into the `answering` task list, the stream is removed in
`finally` and never reset. Add the ADR's handling there: note the exception in the exchange log
(as `ServingEngine` does for HTTP/1.1: "... ended because the protocol server threw <Type>: <Message>"),
then reset the stream unless its answer has already ended (if headers were already sent, the reset
still ends it). Use the existing writer for `RST_STREAM` the PROTOCOL_ERROR and REFUSED_STREAM
paths use.

Stand-in: the throw is an exchange failure; whatever the exchange log already publishes for a throw
on HTTP/1.1 is what this publishes, so an `Surl.Api` observer sees both the same way.

## Acceptance criteria

- [x] An `Http2ConnectionServerTests` test with a handler that throws `InvalidOperationException` before answering shows the client receiving `RST_STREAM` with the ADR's error code (bytes asserted) for that stream, and no `GOAWAY`.
- [x] A test shows a second stream on the same connection answered normally after the first one's handler threw.
- [x] A test shows a handler that throws after sending its `HEADERS` gets the same reset, and one whose stream had already ended gets none.
- [x] The exchange log note for the throw names the exception type and message, asserted in a test.
- [x] `dotnet build Protocols/Http/Surl.Http2.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

curl 8.21.0 should end such a transfer with `CURLE_HTTP2_STREAM` (92); BL-2335 does not measure
this path because the read-only case no longer throws, so the code is checked from RFC 9113 alone.

Delivered in the session (one library plus a two-line log filter). Plan: catch in `Http2ConnectionServer.ServeStreamAsync`; `Http2FrameWriter.HasEndedAnswer` says whether END_STREAM went out.

Choice: a throw that gets no INTERNAL_ERROR (answer ended, stream already reset, exchange cancelled) is still noted, as "sent no INTERNAL_ERROR although ...", written at error level: ADR-0198 amendment 1. The ADR file was added to `touches`; no other task in Doing names it. ADRs README untouched (BL-2340 touches it).

Not measured here against pinned curl: ADR-0198 already measured exit 92 for this RST_STREAM.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: the note is "Exchange <id> reset a stream because the protocol server threw <Type>: <Message> (stream <n>)" and LevelledExchangeLogFactory must write that prefix (touches widened to Surl.Output); an IOException also resets the stream and keeps its note (decision 4).
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. An HTTP/2 stream whose handler throws is noted in the exchange log and reset INTERNAL_ERROR; the connection's other streams carry on.
