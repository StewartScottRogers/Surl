---
id: BL-3004
title: Cover the two untested lines of the WebSocket STOMP session
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-3004 — Cover the two untested lines of the WebSocket STOMP session

## Goal

`Surl.WebSocketSubprotocol.Stomp.UnitLibrary` meets the 100% line coverage gate again.

## Context

Measured by BL-3000 on 2026-12-24: 100% branch coverage, but two lines of `StompSession.cs`, which BL-3000 did not change, are run by no test.

## Acceptance criteria

- [ ] Each of the two lines is covered by a test of the behaviour it gives, or removed because nothing can reach it.
- [ ] The library has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
