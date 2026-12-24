# Surl.WebSocketSubprotocol.Stomp.UnitLibrary

The `v12.stomp` WebSocket subprotocol, server end, as STOMP 1.2 over WebSocket text messages (one frame per message), as
[ADR-0225](../../../Documentation/Planning/Decisions/ADR-0225-the-websocket-server-speaks-a-subprotocol.md)
decides it (decision 4, and its Log entry for BL-2767, which says where it follows the STOMP text over the ADR's first text).
It plugs into the WebSocket server through the seam in `Surl.WebSocket` (`IWebSocketSubprotocol`); it is registered by `Surl.Composition` (`--ws-subprotocol`).

- `StompSubprotocol` - the one public type; its name is `v12.stomp`, it holds the shared `MessageBus`, the seeded
  `IIdentifierRandom` the session and message ids come from, and the heart-beat interval it offers (0 by default: `0,0`).
- `StompSession` (three partial files) - one connection: `CONNECT`/`STOMP` -> `CONNECTED`, `SUBSCRIBE` -> a bus topic or queue
  subscription and a `MESSAGE` per bus message (never before the answer to its `SUBSCRIBE`, never after the answer to its
  `UNSUBSCRIBE`), `SEND` -> a bus publish, `UNSUBSCRIBE`, `ACK`/`NACK` (a queue message is acknowledged or put back; a topic has nothing to settle), `BEGIN`/`COMMIT`/`ABORT`,
  `DISCONNECT`, and `RECEIPT` for any frame with a `receipt` header. A frame before `CONNECT`, a malformed frame or anything the
  session cannot serve is `ERROR` then a close. Heart-beats are timed on the context's `TimeProvider`. Every frame in or out is
  published as a `WebSocketSubprotocolEvent` (`ReceivedMessage`, `SentMessage`), a `passcode` as `****`.
- `StompFrameReader`, `StompFrameWriter`, `StompHeaderEscaping`, `StompHeartBeat`, `StompMessageFrames`, `StompErrors`,
  `StompRedactor`, `StompSubscription`, `StompOutstandingMessage`, `StompAckMode` - internal helpers. `/topic/<t>` is a bus topic and `/queue/<q>` a bus queue, as the `stomp://` server serves them (BL-2904).

References `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.MessageBus.UnitLibrary` and `Surl.WebSocket.UnitLibrary` only (its
row in ADR-0002's table and `ProtocolIsolationTests`), never another subprotocol library or a protocol server. Its tests are
written from the STOMP 1.2 text (stomp.github.io), never from a client's output, and drive a session with a recording sender;
no network.

Bus files (BL-2955): each frame that takes effect saves the bus (`MessageBus.SaveChangesAsync`, never
cancelled) before its `RECEIPT`, and a refused frame saves before its `ERROR`; `StorageFailed` is noted. An
`auto` queue delivery is acknowledged, and the bus saved again, by the pump only once `SendTextAsync` answered
`WebSocketSendOutcome.TakenWhole` (BL-2959, BL-2962), so its removal is never written before the whole message was handed
to the transport. A delivery dropped or written in part because a close was decided first - the session's own, or one the
exchange decided (the client's `CLOSE`, a protocol error, `--max-message`) - stays unacknowledged and goes back to its queue
when the session leaves the bus. A session disposed while such a message is being sent leaves the bus only after that send,
so what was sent is not delivered again and what was not goes back to its queue. A frame is published as `SentMessage`
only when it was taken whole.

Ending a session puts its unacknowledged queue messages back, marked redelivered. The session is `IAsyncDisposable`
too: the exchange awaits it, and it saves the bus (never cancelled, a failed write noted) once it has left the bus, which
an `auto` delivery being sent puts off (BL-2966). An `UNSUBSCRIBE` is saved by its own frame's save.

Exchange naming (BL-3000, ADR-0124 decision 1): the session's bus connection is made with the upgrade's exchange
(`context.ExchangeId`, `ListenUrl`, `Scheme`), so every bus change a frame makes names it, a SEND to `/queue/<q>` included.
