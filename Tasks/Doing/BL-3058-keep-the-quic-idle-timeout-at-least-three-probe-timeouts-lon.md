---
id: BL-3058
title: Keep the QUIC idle timeout at least three probe timeouts long
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary/QuicServerConnection.cs, Protocols/Http/Surl.Quic.UnitTests/QuicServerConnectionTests.cs]
requirement: FR-055
created: 2026-12-27
completed:
---
# BL-3058 — Keep the QUIC idle timeout at least three probe timeouts long

## Goal

surl's QUIC connection is never discarded as idle sooner than three current probe timeouts after its idle timer last restarted.

## Context

RFC 9000 section 10.1: "endpoints MUST increase the idle timeout period to be at least three times the current Probe Timeout (PTO)". `QuicServerConnection.IdleDeadline` is `lastActivity + idleTimeout` with no such floor (found by reading it, BL-3055, 2026-12-27). It did not bind in BL-3055's runs: on loopback three probe timeouts are far under 2 s. It matters on a slow path with a short `--idle-timeout`.

## Acceptance criteria

- [ ] A unit test on `TimeProvider` shows a connection whose probe timeout is longer than a third of the idle timeout is still open at the idle timeout and discarded at three probe timeouts.
- [ ] A unit test shows a connection with a short round-trip time is still discarded at the idle timeout.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
