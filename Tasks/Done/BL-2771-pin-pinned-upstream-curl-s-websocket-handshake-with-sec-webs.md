---
id: BL-2771
title: Pin pinned upstream curl's WebSocket handshake with Sec-WebSocket-Protocol against surl
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2768]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlNegotiatesAWebSocketSubprotocolWithSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2771 — Pin pinned upstream curl's WebSocket handshake with Sec-WebSocket-Protocol against surl

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 negotiating a subprotocol with `surl --ws-subprotocol`:
- the handshake request carries `Sec-WebSocket-Protocol`, and the `101` names the chosen one;
- a libcurl WebSocket program run by `Run-LibcurlWebSocketScript.cs` sends graphql-transport-ws `connection_init` and receives `connection_ack`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21.

Oracle: the handshake is upstream curl's (RFC 6455 section 4). The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778) speaks `ws://`. Record the handshake with `Record-CurlExchange.ps1` first. The subprotocol messages are judged by graphql-ws's `PROTOCOL.md` (ADR-0225). `UpstreamCurlTalksToSurlOverWebSocketTests` and `Run-LibcurlWebSocketScript.cs` are the models. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlNegotiatesAWebSocketSubprotocolWithSurlTests` holds both cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] The cases check curl's exit code, the `101`'s `Sec-WebSocket-Protocol`, and the `connection_ack` text.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Pinned curl 8.21.0 negotiates ws subprotocols with surl: four recorded upgrade requests, live cases, libcurl connection_ack; --header added to the libcurl driver
