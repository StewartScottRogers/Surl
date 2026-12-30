---
id: BL-3093
title: End a fault rule's delay on an HTTP/2 proxy stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3093 — End a fault rule's delay on an HTTP/2 proxy stream when the client resets it

## Goal

A delay injected by a fault rule on an HTTP/2 proxy stream ends when that stream is reset.

## Context

`Http2ProxyStreamHandler`: the delay is held until the whole exchange ends, even after the client resets the stream.
Found by BL-3091. Check the other HTTP/2 hosts' fault delays too and file what you find. A login delay already being
served stays with the exchange, so a reset cannot speed up password guessing (BL-3091).

## Acceptance criteria

- [x] A test resets a delayed stream and sees its handler end, with a test-side timeout.
- [x] The failed-login delay is unchanged.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.HttpProxy.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

`Http2ProxyStreamHandler` now asks the fault plan with the stream's token. The login is still judged with the exchange's token (unchanged).
Proxy coverage 100% line and branch, 0 failing members. The same defect is in the HTTP server, WebSocket, gRPC and DNS over HTTPS HTTP/2 hosts: filed BL-3094 to BL-3097.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A fault rule's delay on an HTTPS proxy HTTP/2 stream now ends when the client resets the stream.
