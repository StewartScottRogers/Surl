---
id: BL-2781
title: Carry WebSocket over an HTTP/3 extended CONNECT stream (RFC 9220)
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2780, BL-2880]
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2781 — Carry WebSocket over an HTTP/3 extended CONNECT stream (RFC 9220)

## Goal

The WebSocket server implements `Surl.Http3`'s `IHttp3ExtendedConnectHandler` for `:protocol: websocket`. It answers `200` and runs the same WebSocket session over the request stream's DATA frames.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. ADR-0227 (BL-2778) is the design, including how an HTTP/3 listener reaches this handler. BL-2780 made the session transport-neutral. `Surl.Http3` already advertises `SETTINGS_ENABLE_CONNECT_PROTOCOL` for WebTransport, and WebTransport's handler is the model. Add the `Surl.Http3` project reference here as ADR-0227's row allows.

Oracle: specification (ADR-0210): RFC 9220 sections 3 and 4, and RFC 6455 section 5. Test frames are written by hand with `Surl.Qpack`.

## Acceptance criteria

- [x] An HTTP/3 extended CONNECT for `/` with echo on gets `200`, and a masked frame comes back unmasked (a test).
- [x] A subprotocol is negotiated as over HTTP/2 (a test).
- [x] A FIN or reset of the stream ends the session, and a WebSocket close ends the stream (tests).
- [x] The event stream shows the WebSocket opened over HTTP/3 (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.
- [x] Decision 2's table answers over HTTP/3 as over HTTP/2, the malformed rows with `H3_MESSAGE_ERROR` (tests).

## Notes

ADR-0227 decision 1: the handler is `WebSocketHttp3ExtendedConnectHandler`, public in `Surl.Protocol.Ws`, `Protocol` = `websocket`, registered by composition in the HTTP/3 listener's `Http3ServerOptions.ExtendedConnectHandlers` (BL-2782); `Surl.Protocol.Http` sees only the interface. The refusal table is decision 2 with `H3_MESSAGE_ERROR` for the malformed rows and `:scheme` always `https`; an unregistered `:protocol` is already `501`. Closing: FIN orderly, `H3_REQUEST_CANCELLED` abortive. `Surl.Http3` advertises `SETTINGS_H3_DATAGRAM` with the handler too, which does nothing for a WebSocket and is left as is. It publishes `WebSocketOpenedEvent` with `HttpVersion` `3` (BL-2880).

Done (BL-2781): `WebSocketHttp3ExtendedConnectHandler` (public), `Http3StreamWebSocketTransport`, shared helpers added to `WebSocketHandshakePolicy` (and used by `WebSocketHttp2Connection`), `Surl.Http3` reference and its `ProtocolIsolationTests` allowance. Tests: `WsHttp3Tests` (32 cases) drive a real `Http3ConnectionServer` through the in-memory QUIC test client. `H3_REQUEST_CANCELLED` (0x10c) is cast, as `Http3ErrorCode` does not name it. Coverage of Surl.Protocol.Ws.UnitLibrary: line 100, branch 100. The `--ws-extended-connect` option, composition's registration and the ALPN offer stay with BL-2881 and BL-2782. BL-2910 (`CLOSE` 1001 at a limit) is not fixed for HTTP/3 either: the connection cuts the stream's writes once the exchange is cancelled.

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by ADR-0227 (BL-2778).
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. WebSocket opens over an HTTP/3 extended CONNECT stream (RFC 9220) through WebSocketHttp3ExtendedConnectHandler
