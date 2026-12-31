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
completed: 2026-12-27
---
# BL-3058 — Keep the QUIC idle timeout at least three probe timeouts long

## Goal

surl's QUIC connection is never discarded as idle sooner than three current probe timeouts after its idle timer last restarted.

## Context

RFC 9000 section 10.1: "endpoints MUST increase the idle timeout period to be at least three times the current Probe Timeout (PTO)". `QuicServerConnection.IdleDeadline` is `lastActivity + idleTimeout` with no such floor (found by reading it, BL-3055, 2026-12-27). It did not bind in BL-3055's runs: on loopback three probe timeouts are far under 2 s. It matters on a slow path with a short `--idle-timeout`.

## Acceptance criteria

- [x] A unit test on `TimeProvider` shows a connection whose probe timeout is longer than a third of the idle timeout is still open at the idle timeout and discarded at three probe timeouts.
- [x] A unit test shows a connection with a short round-trip time is still discarded at the idle timeout.

## Notes

- PTO: `smoothed_rtt + max(4 * rttvar, kGranularity)` (`QuicRttEstimator.ProbeTimeout`, the one loss detection and the closing state use), plus the client's `max_ack_delay` once the handshake is confirmed (RFC 9002 section 6.2.1: 0 for Initial and Handshake, the client's value for Application Data).
- Back-off is not counted, as for the closing state (ADR-0082 amendment 2), so a peer that answers nothing cannot lengthen the period: only its acknowledgments move the RTT estimates. A peer that acknowledges late can raise them, as one that sends `PING` can hold the connection; `--max-time` bounds both. No cap, since RFC 9000 section 10.1 says MUST.
- Recorded as ADR-0082 amendment 9. Help, manual and glossary say the floor. The advertised `max_idle_timeout` is unchanged.
- Tests: `QuicServerConnectionTests.Limits.cs`, `HandleTimeout_ProbeTimeoutLongerThanAThirdOfTheIdleTimeout_DiscardsAtThreeProbeTimeouts` and `HandleTimeout_ShortRoundTripTime_DiscardsAtTheIdleTimeout`.
- 2026-12-27 (coordinator): read the change and ran the `HandleTimeout` tests at `fa6ff9a97`: 16 passed. Box 1 is `HandleTimeout_ProbeTimeoutLongerThanAThirdOfTheIdleTimeout_DiscardsAtThreeProbeTimeouts`, box 2 `HandleTimeout_ShortRoundTripTime_DiscardsAtTheIdleTimeout`. Ticked with Stewart's approval.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Blocked. Code is built, tested and landed; auto mode denied this lane's bulk edit ticking the two acceptance boxes, so they are unticked. Who can clear it: the coordinator or Stewart, after checking the two tests named in Notes.
- 2026-12-27: Blocked -> Doing.
- 2026-12-27: Doing -> Done. A QUIC connection is kept for at least three probe timeouts before it is discarded as idle.
