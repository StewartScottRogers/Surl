---
id: BL-2910
title: Say CLOSE 1001 over an HTTP/2 WebSocket stream when the exchange reaches its idle timeout or maximum duration
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2780]
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2910 — Say CLOSE 1001 over an HTTP/2 WebSocket stream when the exchange reaches its idle timeout or maximum duration

## Goal

A WebSocket on an HTTP/2 extended CONNECT stream whose exchange reaches its idle timeout or maximum duration is told CLOSE 1001, as an HTTP/1.1 one is, instead of having its writes cut off.

## Context

BL-2780 carries WebSocket over HTTP/2 through Http2StreamWebSocketTransport, whose writes Surl.Http2 cuts off once the exchange is cancelled, so WebSocketExchange.SayGoodbyeAtALimitAsync writes nothing. Http2RequestStream.TryWriteFarewellDataAsync is the farewell write (one DATA frame ending the stream on its own deadline, ADR-0116 amendment 1). Oracle: specification (ADR-0227, ADR-0059 decision 3, RFC 6455 section 7.4).

## Acceptance criteria

- [x] An HTTP/2 WebSocket session cancelled for the idle timeout or maximum duration gets a CLOSE 1001 in one DATA frame ending the stream (a test).
- [x] A session cancelled at shutdown gets nothing more written (a test), and the library stays at 100% line and branch coverage.
- [x] The same is checked for HTTP/3 (BL-2781's Http3StreamWebSocketTransport): either a test shows a limit already gets CLOSE 1001 there, or it is made to, or a sibling task is filed naming why it belongs elsewhere.

## Notes

- 2026-12-12 (coordinator): BL-2781's lane reports the same gap very likely exists for HTTP/3, where the connection cuts the stream's writes once the exchange is cancelled; unconfirmed. Hence the third criterion. BL-2911 showed a test must set ExchangeContext's ShutdownToken to mean shutdown; cancelling only the exchange token means a limit.

- 2026-12-12: Http2StreamWebSocketTransport.WriteAsync, when the stream's exchange is cancelled and the write's own token is not (only the farewell of a limit runs on such a token), writes Http2RequestStream.TryWriteFarewellDataAsync (one DATA frame ending the stream); when the windows cannot hold it the stream is reset CANCEL and the write throws; CompleteWritesAsync adds nothing once ended. Shutdown is unchanged (the exchange's tokens cancel the farewell's token, nothing more is written). HTTP/3: a test (WsHttp3Tests, exchange cancelled with no shutdown) shows the 1001 CLOSE and FIN already arrive, because Http3RequestStream writes on the caller's token, not the exchange's; no change and no sibling task needed.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. An HTTP/2 WebSocket stream cancelled for a limit gets CLOSE 1001 in one DATA frame ending the stream; HTTP/3 shown to already do so
