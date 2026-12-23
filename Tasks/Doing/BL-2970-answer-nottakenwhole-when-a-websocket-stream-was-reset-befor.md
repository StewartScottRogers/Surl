---
id: BL-2970
title: Answer NotTakenWhole when a WebSocket stream was reset before the write, over HTTP/2 and HTTP/3
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-22
completed:
---
# BL-2970 — Answer NotTakenWhole when a WebSocket stream was reset before the write, over HTTP/2 and HTTP/3

## Goal

A subprotocol session is told `NotTakenWhole` when the message was written to an HTTP/2 or HTTP/3 stream the client had already reset or stopped.

## Context

Found by reading in BL-2966.

- HTTP/2: after the client's `RST_STREAM`, `Http2SendWindows.TakeAsync` returns room without looking at the stream's token while the window is open, and `Http2DataStream.WriteAsync` writes the `DATA` under the connection's token. `SendTextAsync` then answers `TakenWhole`, so a `v12.stomp` `ack:auto` queue message the client never reads is acknowledged and lost. The write may belong in `Surl.Http2` (add it to `touches`) or `Http2StreamWebSocketTransport` can look at `HasRequestBodyEndedEarly` (which a clean client `END_STREAM` does not set).
- HTTP/3: a write after `STOP_SENDING` is not silent. `QuicStream.Write` throws `InvalidOperationException`, which neither `WebSocketExchange` nor `StompSession.IgnoringAGoneSenderAsync` catches, so the session's delivery task faults. Bytes queued before the `STOP_SENDING` are discarded after `TakenWhole`, as with any buffered transport. A client `RESET_STREAM` ends only its own half.

## Acceptance criteria

- [ ] A no-network test resets an HTTP/2 extended `CONNECT` stream and then sends from the session: `SendTextAsync` does not answer `TakenWhole` and no `DATA` follows the reset.
- [ ] A no-network test sends from the session after an HTTP/3 `STOP_SENDING`: the session's sending task does not fault.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
