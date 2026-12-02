---
id: BL-2313
title: WebTransport server ends its QUIC closing period at once on shutdown
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2311]
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-12-02
completed: 2026-12-02
---
# BL-2313 — WebTransport server ends its QUIC closing period at once on shutdown

## Goal

WebTransportProtocolServer passes the exchange's ShutdownToken to the flow server as the token that ends a closing period, so a stop never waits for a QUIC closing or draining state.

## Context

ADR-0196 (BL-2209) decides it; read it first. Needs BL-2311's token. WebTransportProtocolServer cancels the flow loop today only before serving starts.

## Acceptance criteria

- [x] A test with a client connected and the shutdown token cancelled shows the exchange ending without the clock passing the closing state.
- [x] A limit cancellation (not shutdown) still holds the closing state as ADR-0082 Amendment 6 says.
- [x] Coverage, complexity and CRAP gates held.

## Notes

One-line change: the server passes `context.ShutdownToken` as `QuicDatagramFlowServer`'s closing-end token (ADR-0196 decision 4). Two tests added in WebTransportProtocolServerTests (shutdown ends with a frozen clock; a limit cancellation still holds the state). ADR-0196 pointer in ADR-0006 Amendment 4 is left to the last of BL-2312/2313/2314.

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. WebTransport passes ShutdownToken as the closing-end token; tests added
