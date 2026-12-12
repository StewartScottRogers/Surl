---
id: BL-2763
title: Decide how the WebSocket server speaks a subprotocol
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0225-the-websocket-server-speaks-a-subprotocol.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2763 — Decide how the WebSocket server speaks a subprotocol

## Goal

ADR-0225 decides how the WebSocket server does the following:
- picks a subprotocol from the client's `Sec-WebSocket-Protocol` (`graphql-transport-ws`, `wamp.2.json`, `v12.stomp`) and names it in the `101`;
- answers the subprotocol's opening messages: graphql-transport-ws `connection_ack` and one `next` event per `subscribe`; WAMP `WELCOME`, `SUBSCRIBED` and `EVENT`; STOMP `CONNECTED` and `MESSAGE`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. Waiting on it: `ws-subprotocol-speak-a-subprotocol-over-websocket-in-csharp` and its agent twin. Today `--ws-echo` only echoes, the `101` names no subprotocol, and Surl.Api 0.1.18 has no WebSocket member.

What exists:
- `Protocols/Http/Surl.Protocol.Ws.UnitLibrary` (`WebSocketUpgradeResponder`, `WsProtocolServer`);
- `Surl.WebSocket` (framing);
- an extended STOMP server, `AiHelpProse.Stomp.cs`'s, which shares the message bus store.

Protocol servers never reference each other, so the ADR decides two things:
- whether subprotocols plug in through a seam (an `IWebSocketSubprotocol` registered by composition, open for extension);
- whether STOMP over WebSocket reaches the same message bus as `stomp://`. That is a cross-protocol scenario: publish over STOMP-on-WebSocket, consume over `stomp://` or MQTT.

Oracle:
- The handshake is upstream curl's: RFC 6455 sections 1.9 and 4.2.2. Pinned upstream curl 8.21.0 (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778) sends `Sec-WebSocket-Protocol` with `-H` and reads the `101`. BL-2771 pins that.
- The message contents are judged by each subprotocol's specification:
  - graphql-ws's `PROTOCOL.md` (github.com/enisdenjo/graphql-ws) for `graphql-transport-ws`;
  - the WAMP Basic Profile (wamp-proto.org) for `wamp.2.json`;
  - STOMP 1.2 (stomp.github.io) for `v12.stomp`.

## Acceptance criteria

- [x] `ADR-0225-the-websocket-server-speaks-a-subprotocol.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the seam and where each subprotocol lives;
  - the option's name and grammar (which subprotocols are offered; none by default);
  - what is answered when the client offers none the server serves (no `Sec-WebSocket-Protocol` in the `101`, per RFC 6455).
- [x] For each subprotocol, the ADR decides what the server answers and where the events it sends come from: a file, the message bus, or a store the test seeds.
- [x] Stand-in: what the event stream shows (subprotocol chosen, each message), the shared store for STOMP, reset, and the faults that apply.
- [x] The ADR names the `SurlServerOptions` members (WebSocket echo and subprotocols), `start_server`'s reach, and the `websocket` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ADR-0225 decides the WebSocket subprotocol seam, negotiation, option, bus-fed events and stand-in contract; implementation tasks BL-2764 to BL-2771 and BL-2876 stand
