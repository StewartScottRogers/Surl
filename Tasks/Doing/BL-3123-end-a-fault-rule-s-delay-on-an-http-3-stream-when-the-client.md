---
id: BL-3123
title: End a fault rule's delay on an HTTP/3 stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitLibrary]
requirement: none
created: 2026-12-30
completed:
---
# BL-3123 — End a fault rule's delay on an HTTP/3 stream when the client resets it

## Goal

A fault rule's delay on an HTTP/3 stream ends when the client resets that stream.

## Context

`Surl.Http3`'s `Http3RequestStreamServer` gives every stream handler the connection's token, so nothing is cancelled when a client resets one stream, and a delay is held until it elapses or the connection ends. `WebSocketHttp3ExtendedConnectHandler.OpenAsync` is one such handler; other HTTP/3 handlers that apply command-stage faults are likely the same. Found by BL-3095, which fixed HTTP/2 only.

## Acceptance criteria

- [ ] A test resets a delayed HTTP/3 WebSocket stream and sees its handler end, with a test-side timeout.
- [ ] The failed-login delay is unchanged.
- [ ] `Measure-CodeQuality.ps1` reports no failing member in each library touched.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
