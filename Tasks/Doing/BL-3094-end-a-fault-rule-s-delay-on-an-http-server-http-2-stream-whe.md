---
id: BL-3094
title: End a fault rule's delay on an HTTP server HTTP/2 stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3094 — End a fault rule's delay on an HTTP server HTTP/2 stream when the client resets it

## Goal

End a fault rule's delay on an HTTP server HTTP/2 stream when the client resets it.

## Context

`Http2StreamAnswerWriter` passes the stream's token to `HttpRequestAnswerer`, but the answerer asks `HttpCommandFaults` with the connection's `ExchangeContext` (`HttpRequestAnswerer.Faults.cs`), so a delay is held until the whole connection ends, even after the client resets the stream. HTTP/3 request streams use the same answerer and have no per-stream reset token; say what was found for them. Found by BL-3093, which fixed the HTTPS proxy. A login delay already being served stays with the exchange.

## Acceptance criteria

- [ ] A test resets a delayed stream and sees its handler end, with a test-side timeout.
- [ ] The failed-login delay is unchanged.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` reports no failing member.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Backlog. Overlaps BL-3087 (the HTTP library), so not started yet
- 2026-12-30: Backlog -> Doing.
