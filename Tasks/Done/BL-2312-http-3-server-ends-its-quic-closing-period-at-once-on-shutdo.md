---
id: BL-2312
title: HTTP/3 server ends its QUIC closing period at once on shutdown
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2311]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-02
completed: 2026-12-02
---
# BL-2312 — HTTP/3 server ends its QUIC closing period at once on shutdown

## Goal

Http3ProtocolServer passes the exchange's ShutdownToken to the flow server as the token that ends a closing period, so a stop never waits for a QUIC closing or draining state.

## Context

ADR-0196 (BL-2209) decides it; read it first. Needs BL-2311's token. Http3ProtocolServer cancels the flow loop today only before serving starts.

## Acceptance criteria

- [x] A test with a client connected and the shutdown token cancelled shows the exchange ending without the clock passing the closing state.
- [x] A limit cancellation (not shutdown) still holds the closing state as ADR-0082 Amendment 6 says.
- [x] Coverage, complexity and CRAP gates held.

## Notes

One-line change: Http3ProtocolServer passes context.ShutdownToken as ServeAsync closingEndToken. Tests: ServeAsync_ShutdownWithAClientConnected_EndsWithoutTheClockPassingTheClosingState, ServeAsync_LimitCancellationNotShutdown_HoldsTheClosingStateUntilTheClockPassesIt. Http3TestClient gained a Shutdown source. Coverage unaffected (no new branches).

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Http3ProtocolServer passes ShutdownToken so shutdown skips the QUIC closing period
