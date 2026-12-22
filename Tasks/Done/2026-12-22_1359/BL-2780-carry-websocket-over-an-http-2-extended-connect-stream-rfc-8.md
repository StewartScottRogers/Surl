---
id: BL-2780
title: Carry WebSocket over an HTTP/2 extended CONNECT stream (RFC 8441)
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2779, BL-2764, BL-2880]
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs, Protocols/Http/Surl.Protocol.Ws.UnitTests/Surl.Protocol.Ws.UnitTests.csproj]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2780 — Carry WebSocket over an HTTP/2 extended CONNECT stream (RFC 8441)

## Goal

On a connection ADR-0227 routes to HTTP/2, the WebSocket server speaks HTTP/2 through `Surl.Http2` and accepts `CONNECT` with `:protocol: websocket` and `sec-websocket-version: 13`. It answers `200`, negotiating `sec-websocket-protocol` as BL-2764 does, then runs the same WebSocket session (echo, served entries or subprotocol) over the stream.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. ADR-0227 (BL-2778) is the design. BL-2779 built the HTTP/2 seam, and BL-2764 the subprotocol negotiation. Add the `Surl.Http2` project reference here as ADR-0227's row allows. Several WebSockets may share one HTTP/2 connection, each on its own stream.

Oracle: specification (ADR-0210): RFC 8441 section 5 and RFC 6455 section 5 (frames, masking from the client, close). Test bytes are written from them.

## Acceptance criteria

- [x] An HTTP/2 extended CONNECT for `/` with `--ws-echo` on gets `200`, and a masked text frame sent on the stream comes back unmasked (a test).
- [x] Two WebSockets on two streams of one connection are served independently (a test).
- [x] A subprotocol offered in `sec-websocket-protocol` is chosen and named in the `200` (a test).
- [x] A missing or wrong `sec-websocket-version` gets the answer ADR-0227 names (a test).
- [x] The event stream shows the WebSocket opened over HTTP/2 (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.
- [x] A request that fails a row of ADR-0227 decision 2's table gets exactly that row's answer (one test per row), and a `sec-websocket-key` is ignored with no `sec-websocket-accept` in the `200` (tests).
- [x] An HTTP/1.1 `Upgrade` on the same `ws` listener still gets `101` after the preface check (a test).
- [x] A client `RST_STREAM` `CANCEL` ends the session with no `CLOSE`, and the server's orderly close ends the stream with END_STREAM (tests).

## Notes

ADR-0227 decisions 1, 2 and 4: `Surl.Protocol.Ws` gains references to `Surl.Http2` and `Surl.Http3` (the `ProtocolIsolationTests` allowance for both is added here). Reaching HTTP/2: on `ws` the client preface (`Http2ConnectionPreface`) means prior knowledge and goes to `Http2ConnectionServer`, and `Upgrade: h2c` is not served; on `wss` the agreed ALPN `h2` (`TlsSession.ApplicationProtocol`) does. Composition's offer of `h2` and the option are BL-2881 and BL-2782, so this task takes the choice as a constructor flag. The session body (echo, served entries, ADR-0225 subprotocols) becomes one piece of code over a duplex stream that HTTP/1.1 also uses. The refusal table is ADR-0227 decision 2. Closing: END_STREAM is orderly, `RST_STREAM` `CANCEL` abortive. The HTTP/1.1 path publishes `WebSocketOpenedEvent` (BL-2880) with `HttpVersion` `1.1`, and this one with `2`.

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by ADR-0227 (BL-2778).
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Delivered in `Surl.Protocol.Ws.UnitLibrary`: `WsProtocolServer`'s `servesHttp2` flag, `WebSocketHttp2Connection` (decision 2's table over the `Surl.Http2` extended-CONNECT seam), one session body over `IWebSocketTransport` (HTTP/1.1 connection or HTTP/2 stream), `WebSocketOpenedEvent` published for HTTP/1.1 (`1.1`) and HTTP/2 (`2`). Library at 100% line and branch, worst CRAP 8. Not done here, as the task says: composition's ALPN offer and the option (BL-2881, BL-2782). A session cancelled at an idle timeout or maximum duration over HTTP/2 ends with the stream's writes cut off rather than a `CLOSE` 1001 farewell; filed as BL-2910.
- 2026-12-12: Doing -> Done. WebSocket opens over an HTTP/2 extended CONNECT stream (RFC 8441) on a ws or wss server given the servesHttp2 flag, sharing one session body with HTTP/1.1; WebSocketOpenedEvent published for 1.1 and 2
