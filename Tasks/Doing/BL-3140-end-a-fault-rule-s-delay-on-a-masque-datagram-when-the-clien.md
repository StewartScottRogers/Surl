---
id: BL-3140
title: End a fault rule's delay on a MASQUE datagram when the client resets its HTTP/3 stream
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3140 — End a fault rule's delay on a MASQUE datagram when the client resets its HTTP/3 stream

## Goal

A fault rule's delay on an HTTP Datagram of a MASQUE HTTP/3 tunnel ends when the client resets the request stream.

## Context

BL-3134 ended the CONNECT's delay only. `MasqueFaultingTunnelStream.IsDroppedAsync` still holds a `receive` or `send` delay under the exchange's token, so a reset tunnel stays until the delay elapses. `Http3RequestStream.UntilClientAbandonsAsync` (BL-3123) is the way to end it.

## Acceptance criteria

- [ ] A test resets a tunnel whose datagram is delayed and sees its handler end, with a test-side timeout.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
