---
id: BL-2209
title: Decide whether surl's shutdown ends a QUIC closing period at once
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: none
created: 2026-11-28
completed:
---
# BL-2209 — Decide whether surl's shutdown ends a QUIC closing period at once

## Goal

A decision record says how long a QUIC closing period may hold `surl`'s shutdown, or a `Surl.Api` instance's stop, and files the work if the code differs.

## Context

Found by reading while working BL-2188 (2026-11-28); nothing was run. ADR-0082 amendment 6 holds a served flow open through the closing state and ends it at once on server stop, which `QuicDatagramFlowLoop` does when the token it is served with is cancelled. `Http3ProtocolServer`, `WebTransportProtocolServer` and `DnsOverQuicProtocolServer` cancel that token only when the exchange is cancelled before serving starts. `ServingEngine` waits its five-second grace, cancels the exchanges' `ShutdownToken` and then waits for every exchange to end, so the closing period (three probe timeouts, the client's `max_ack_delay` included, which a client may set up to 16383 ms) appears to lengthen a stop. Check whether stopping the listeners ends the flow sooner before deciding. ADR-0006 amendment 4's "What a test sees" records today's reading. Stand-in: a test that stops an instance with a QUIC client connected should know how long the stop takes.

## Acceptance criteria

- [ ] A decision record, marked "Decided by Claude under Stewart's delegation", states the longest a QUIC closing period may hold a stop, for HTTP/3, WebTransport and DNS over QUIC.
- [ ] It says from the code whether stopping the listeners ends such a flow, naming the types that show it.
- [ ] The decisions index is current.
- [ ] If code must change, the implementation tasks are filed, one library each, and their IDs are in this task's Log; otherwise the Log says no code changes.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed while working BL-2188.
- 2026-12-02: Backlog -> Doing.
