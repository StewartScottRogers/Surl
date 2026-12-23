---
id: BL-2962
title: Tell a WebSocket subprotocol session when the exchange drops a message it sends after a close was decided
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.WebSocket.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests]
requirement: none
created: 2026-12-22
completed:
---
# BL-2962 — Tell a WebSocket subprotocol session when the exchange drops a message it sends after a close was decided

## Goal

A subprotocol session never takes a message the exchange dropped, or wrote only in part, for sent.

## Context

Found doing BL-2959. `IWebSocketMessageSender.SendTextAsync` completes successfully when it drops a message because a close was decided (`WebSocketExchange`), and after writing only some frames of a long message. A close the exchange decides itself (the client's `CLOSE`, a protocol error, `--max-message`) is invisible to the session, so the `v12.stomp` `ack:auto` delivery sent in that moment is acknowledged and its removal written, and the message is lost. Other subprotocols that act on a completed send are to be checked too (add their folders to `touches`).

## Acceptance criteria

- [ ] A no-network unit test drops an `ack:auto` `v12.stomp` delivery because the client sent `CLOSE`, restarts over the bus files and finds the message still queued.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
