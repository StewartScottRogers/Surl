---
id: BL-2314
title: DNS over QUIC server ends its QUIC closing period at once on shutdown
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2311]
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-02
completed:
---
# BL-2314 — DNS over QUIC server ends its QUIC closing period at once on shutdown

## Goal

DnsOverQuicProtocolServer passes the exchange's ShutdownToken to the flow server as the token that ends a closing period, so a stop never waits for a QUIC closing or draining state.

## Context

ADR-0196 (BL-2209) decides it; read it first. Needs BL-2311's token. DnsOverQuicProtocolServer cancels the flow loop today only before serving starts.

## Acceptance criteria

- [ ] A test with a client connected and the shutdown token cancelled shows the exchange ending without the clock passing the closing state.
- [ ] A limit cancellation (not shutdown) still holds the closing state as ADR-0082 Amendment 6 says.
- [ ] Coverage, complexity and CRAP gates held.

## Notes

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
