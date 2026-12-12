---
id: BL-2764
title: Negotiate Sec-WebSocket-Protocol in Surl.Protocol.Ws
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2763, BL-2876]
touches: [Protocols/Http/Surl.WebSocket.UnitLibrary, Protocols/Http/Surl.WebSocket.UnitTests, Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2764 — Negotiate Sec-WebSocket-Protocol in Surl.Protocol.Ws

## Goal

The WebSocket server is given the subprotocols it serves, through the seam ADR-0225 decides. It picks the first one the client offers in `Sec-WebSocket-Protocol` that it serves, names it in the `101`, and hands the session to that subprotocol's handler. When none match, it answers as ADR-0225 says. The chosen subprotocol is published.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. ADR-0225 (BL-2763) is the design. `WebSocketUpgradeResponder` builds the `101`, and `WsProtocolServer` runs the session. Subprotocol handlers come in BL-2765 to BL-2767; here a test handler is used.

Oracle: upstream curl and RFC 6455 sections 1.9, 4.2.2 and 11.3.4 (field syntax, comma-separated tokens, the server echoes exactly one). BL-2771 pins pinned upstream curl 8.21.0's handshake.

## Acceptance criteria

- [x] An offer `Sec-WebSocket-Protocol: a, b` with `b` served gets a `101` with `Sec-WebSocket-Protocol: b`, and the test handler runs (a test).
- [x] An offer of nothing served gets the `101` ADR-0225 decides, without the field (a test).
- [x] A malformed field is handled as RFC 6455 and ADR-0225 say (a test).
- [x] With no subprotocols configured, the server behaves exactly as before, echo included (a test).
- [x] The chosen subprotocol is published on the event stream (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

ADR-0225 decisions 1 and 2: the seam IWebSocketSubprotocol, IWebSocketSubprotocolSession (with RedactMessage) and WebSocketSubprotocolSet live in Surl.WebSocket; negotiation (first name in the client's order that the server serves; none served: no field in the 101; a non-token element: 400) and publishing WebSocketSubprotocolEvent (BL-2876) live in Surl.Protocol.Ws. Also --ws-subprotocol-required semantics (400 when the offer names none served). Update Surl.Protocol.Ws.UnitLibrary/CLAUDE.md (the 101 names no subprotocol only when none is chosen).

## Implementation notes (2026-12-12)

Seam in Surl.WebSocket (IWebSocketSubprotocol, IWebSocketSubprotocolSession, WebSocketSubprotocolContext, IWebSocketMessageSender, WebSocketSubprotocolSet, WebSocketSubprotocolOffer); negotiation and the Negotiated event in Surl.Protocol.Ws (published before the 101). Measured: Surl.WebSocket 100%/100% line/branch, Surl.Protocol.Ws 100%/100%, CRAP worst 8. Offer tests use the recorded upgrade with the field added; BL-2771 pins curl's own bytes. Malformed-field 400 applies only when a subprotocol is served (ADR-0225 Log).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The Ws server negotiates Sec-WebSocket-Protocol (first client-listed name served, one echoed, 400 on malformed or required-unmet), hands the session to the chosen subprotocol and publishes Negotiated before the 101
