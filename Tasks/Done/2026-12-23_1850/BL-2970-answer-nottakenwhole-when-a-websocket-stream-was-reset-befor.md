---
id: BL-2970
title: Answer NotTakenWhole when a WebSocket stream was reset before the write, over HTTP/2 and HTTP/3
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests, Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests, Protocols/Http/Surl.Http3.TestClient.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2970 — Answer NotTakenWhole when a WebSocket stream was reset before the write, over HTTP/2 and HTTP/3

## Goal

A subprotocol session is told `NotTakenWhole` when the message was written to an HTTP/2 or HTTP/3 stream the client had already reset or stopped.

## Context

Found by reading in BL-2966.

- HTTP/2: after the client's `RST_STREAM`, `Http2SendWindows.TakeAsync` returns room without looking at the stream's token while the window is open, and `Http2DataStream.WriteAsync` writes the `DATA` under the connection's token. `SendTextAsync` then answers `TakenWhole`, so a `v12.stomp` `ack:auto` queue message the client never reads is acknowledged and lost. The write may belong in `Surl.Http2` (add it to `touches`) or `Http2StreamWebSocketTransport` can look at `HasRequestBodyEndedEarly` (which a clean client `END_STREAM` does not set).
- HTTP/3: a write after `STOP_SENDING` is not silent. `QuicStream.Write` throws `InvalidOperationException`, which neither `WebSocketExchange` nor `StompSession.IgnoringAGoneSenderAsync` catches, so the session's delivery task faults. Bytes queued before the `STOP_SENDING` are discarded after `TakenWhole`, as with any buffered transport. A client `RESET_STREAM` ends only its own half.

## Acceptance criteria

- [x] A no-network test resets an HTTP/2 extended `CONNECT` stream and then sends from the session: `SendTextAsync` does not answer `TakenWhole` and no `DATA` follows the reset.
- [x] A no-network test sends from the session after an HTTP/3 `STOP_SENDING`: the session's sending task does not fault.

## Notes

- HTTP/2: the answer is decided in `Http2FrameWriter.TryWriteDataAsync`, which asks `Http2Stream.IsClosedByRstStream` while it holds the connection. Ordinary HTTP/2 responses had the same fault and are fixed by the same check.
- HTTP/3: `QuicStream.Write` refuses under the connection's lock; `Http3StreamWebSocketTransport` takes that refusal only when `Http3RequestStream.HasClientStoppedAnswer`.
- Header blocks and `WINDOW_UPDATE` after `RST_STREAM` are a follow-up task.
- Coverage measured: Surl.Http2, Surl.Http3 and Surl.Protocol.Ws 100% line and branch, no failing member.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. A send on a WebSocket stream the client reset (HTTP/2) or stopped (HTTP/3) answers NotTakenWhole; no DATA follows an RST_STREAM.
