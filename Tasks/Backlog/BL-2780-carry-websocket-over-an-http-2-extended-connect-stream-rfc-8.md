---
id: BL-2780
title: Carry WebSocket over an HTTP/2 extended CONNECT stream (RFC 8441)
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2779, BL-2764]
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2780 — Carry WebSocket over an HTTP/2 extended CONNECT stream (RFC 8441)

## Goal

On a connection ADR-0227 routes to HTTP/2, the WebSocket server speaks HTTP/2 through `Surl.Http2` and accepts `CONNECT` with `:protocol: websocket` and `sec-websocket-version: 13`. It answers `200`, negotiating `sec-websocket-protocol` as BL-2764 does, then runs the same WebSocket session (echo, served entries or subprotocol) over the stream.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. ADR-0227 (BL-2778) is the design. BL-2779 built the HTTP/2 seam, and BL-2764 the subprotocol negotiation. Add the `Surl.Http2` project reference here as ADR-0227's row allows. Several WebSockets may share one HTTP/2 connection, each on its own stream.

Oracle: specification (ADR-0210): RFC 8441 section 5 and RFC 6455 section 5 (frames, masking from the client, close). Test bytes are written from them.

## Acceptance criteria

- [ ] An HTTP/2 extended CONNECT for `/` with `--ws-echo` on gets `200`, and a masked text frame sent on the stream comes back unmasked (a test).
- [ ] Two WebSockets on two streams of one connection are served independently (a test).
- [ ] A subprotocol offered in `sec-websocket-protocol` is chosen and named in the `200` (a test).
- [ ] A missing or wrong `sec-websocket-version` gets the answer ADR-0227 names (a test).
- [ ] The event stream shows the WebSocket opened over HTTP/2 (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
