---
id: BL-2966
title: Write STOMP over WebSocket redelivered marks to the data directory when a session ends
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2962]
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests, Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests, Protocols/Http/Surl.WebSocket.UnitLibrary]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2966 — Write STOMP over WebSocket redelivered marks to the data directory when a session ends

## Goal

A STOMP over WebSocket session that ends without acknowledging a queue message leaves it marked redelivered in the data directory.

## Context

Found by reading in BL-2963's audit. `StompSession.Dispose` and `EndAutoDelivery` call `busConnection.Dispose()`, and nothing saves afterwards, including after `DISCONNECT`, so a delivered and unacknowledged durable message restarts unmarked. Depends on BL-2962, which changes how these sessions are told an exchange dropped. Save without cancellation, noting a failed write.

## Acceptance criteria

- [x] A unit test with no network subscribes in `client` ack mode to a queue holding a durable message, ends the session without ACK, restarts over the bus files and finds the message redelivered.

## Notes

- `StompSession` is now `IAsyncDisposable`: `Dispose` still stops sending before the `CLOSE`; `DisposeAsync`, which `WebSocketExchange` awaits before `RunAsync` returns, waits until the session has left the bus (put off by an `auto` delivery being sent) and saves. The HTTP/2 transport's write now ends when its token is cancelled, so a delivery given up on does not hold that wait. Bytes sent are unchanged.
- The connection-lost, held auto delivery and failed-write tests failed before the fix. After `DISCONNECT` the mark was already written by that frame's own save, which follows the delivery; an `UNSUBSCRIBE` is saved the same way. Both are pinned by tests.
- `touches` widened: the session's end is the exchange's (Surl.Protocol.Ws), and the seam's XML comment is in Surl.WebSocket.
- Measured: 100% line and branch for Surl.Protocol.Ws, Surl.WebSocket and Surl.WebSocketSubprotocol.Stomp.
- Filed BL-2970: a write to a reset HTTP/2 stream is silently sent and answered `TakenWhole`.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. A v12.stomp session's end is awaited and saves the bus, so unacknowledged queue messages restart marked redelivered.
