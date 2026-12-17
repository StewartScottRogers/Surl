---
id: BL-2915
title: Publish the WireGuard peer's tunnel-session ended event when the peer stops, not only after REJECT_AFTER_TIME
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2915 — Publish the WireGuard peer's tunnel-session ended event when the peer stops, not only after REJECT_AFTER_TIME

## Goal

A test can observe a WireGuard tunnel session's ended event without waiting 180 seconds.

## Context

BL-2908 found 2026-12-17 that WireGuardProtocolServer publishes TunnelSessionEvent ended only when a session passes REJECT_AFTER_TIME (180 s) or is replaced (ExpireSessions, ConfirmKey), so CurlPortClientTunnelsSurlWireGuardTests could not wait for it and asserts the established event's PacketsReceived instead. Publish ended for every confirmed session when the peer's exchange is cancelled or the server stops, and consider a configurable session timeout. Time comes from the injected TimeProvider.

## Acceptance criteria

- [x] Stopping a SurlServer with a confirmed WireGuard session publishes TunnelSessionEvent ended with its packet counts, covered by a unit test.
- [x] CurlPortClientTunnelsSurlWireGuardTests may again assert ended.

## Notes

Cause: WireGuardTunnel.DisposeAsync already ended every confirmed session, but SurlServer.StopServingAsync stopped the recording before disposing the composed serving, so the ended events were published after the record subscription closed. Fix: dispose the serving first (SurlServer.cs). Test: SurlServerTests.WireGuard.cs StopAsync_WireGuardSessionConfirmed_RecordsTheSessionEndedWithItsPacketCounts.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. Stopping a SurlServer now records each confirmed WireGuard session's ended event (serving disposed before the recording ends)
