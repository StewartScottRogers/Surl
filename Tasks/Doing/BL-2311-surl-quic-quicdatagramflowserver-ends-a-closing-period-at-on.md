---
id: BL-2311
title: Surl.Quic: QuicDatagramFlowServer ends a closing period at once once a shutdown token is cancelled
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests]
requirement: none
created: 2026-12-02
completed:
---
# BL-2311 — Surl.Quic: QuicDatagramFlowServer ends a closing period at once once a shutdown token is cancelled

## Goal

QuicDatagramFlowServer.ServeAsync takes an optional second token which, once cancelled, ends a flow that is in its closing or draining state at once and does nothing to one still open.

## Context

ADR-0196 (BL-2209) decides it; read it first. Today only the first token ends the loop in the closing state, and the three servers cancel it only before serving starts. Files: QuicDatagramFlowServer.cs, QuicDatagramFlowLoop.cs. The new token must never stop a flow before the loop has sent its CONNECTION_CLOSE.

## Acceptance criteria

- [ ] An overload or optional parameter takes the token; existing callers behave as before.
- [ ] Tests: cancelled in the closing state, the flow ends at once on a clock that does not move; cancelled while the connection is open, the loop keeps running and sends the close when the application ends.
- [ ] Coverage, complexity and CRAP gates held.

## Notes

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
