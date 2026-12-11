---
id: BL-2781
title: Carry WebSocket over an HTTP/3 extended CONNECT stream (RFC 9220)
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2780]
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2781 — Carry WebSocket over an HTTP/3 extended CONNECT stream (RFC 9220)

## Goal

The WebSocket server implements `Surl.Http3`'s `IHttp3ExtendedConnectHandler` for `:protocol: websocket`. It answers `200` and runs the same WebSocket session over the request stream's DATA frames.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. ADR-0227 (BL-2778) is the design, including how an HTTP/3 listener reaches this handler. BL-2780 made the session transport-neutral. `Surl.Http3` already advertises `SETTINGS_ENABLE_CONNECT_PROTOCOL` for WebTransport, and WebTransport's handler is the model. Add the `Surl.Http3` project reference here as ADR-0227's row allows.

Oracle: specification (ADR-0210): RFC 9220 sections 3 and 4, and RFC 6455 section 5. Test frames are written by hand with `Surl.Qpack`.

## Acceptance criteria

- [ ] An HTTP/3 extended CONNECT for `/` with echo on gets `200`, and a masked frame comes back unmasked (a test).
- [ ] A subprotocol is negotiated as over HTTP/2 (a test).
- [ ] A FIN or reset of the stream ends the session, and a WebSocket close ends the stream (tests).
- [ ] The event stream shows the WebSocket opened over HTTP/3 (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
