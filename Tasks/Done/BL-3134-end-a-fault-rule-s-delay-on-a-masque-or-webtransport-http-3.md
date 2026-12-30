---
id: BL-3134
title: End a fault rule's delay on a MASQUE or WebTransport HTTP/3 stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3134 — End a fault rule's delay on a MASQUE or WebTransport HTTP/3 stream when the client resets it

## Goal

A fault rule's delay on a MASQUE or WebTransport HTTP/3 stream ends when the client resets that stream.

## Context

`MasqueConnectFaults` and `WebTransportConnectFaults` hold delays under the connection's token. Use `Http3RequestStream.UntilClientAbandonsAsync` (BL-3123) for the delay alone; login work stays on the exchange's token.

## Acceptance criteria

- [x] A test per server resets a delayed stream and sees its handler end, with a test-side timeout.
- [x] A login being judged is not cancelled by the reset.

## Notes

- `FindOnStreamAsync` in each ConnectFaults class runs the delay under `Http3RequestStream.UntilClientAbandonsAsync`; an abandoned CONNECT gets no answer and, on MASQUE, no tunnel event.
- Coverage: 0 failing members in both libraries. Datagram delays in `MasqueFaultingTunnelStream` are BL-3140.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A fault rule's delay on a MASQUE or WebTransport HTTP/3 stream ends when the client resets it
