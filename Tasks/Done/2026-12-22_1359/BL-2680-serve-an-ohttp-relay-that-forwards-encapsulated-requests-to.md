---
id: BL-2680
title: Serve an OHTTP relay that forwards encapsulated requests to a gateway
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2679]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2680 — Serve an OHTTP relay that forwards encapsulated requests to a gateway

## Goal

Given a relay path and a gateway URL, the HTTP server forwards each `POST` of `message/ohttp-req` to the gateway through `IOriginConnector`, without the client's identifying fields, and returns the gateway's `message/ohttp-res` unchanged.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. ADR-0215 (BL-2675) decides which fields pass and how the gateway URL is reached. The relay may be the same instance's gateway or another `surl`.

The server constructs no socket; it uses `IOriginConnector`, tested with `InMemoryOriginConnector`.

Oracle: specification (ADR-0210): RFC 9458 section 6 (the relay's duties: no client identity forwarded; errors such as `502`), with sections 7 and 8 for what must not be added.

## Acceptance criteria

- [x] A `message/ohttp-req` POST to the relay path reaches the in-memory gateway with only the fields ADR-0215 lets pass, and the gateway's answer comes back byte for byte (tests).
- [x] The client's address and its `Forwarded`, `Cookie` and `Authorization` fields never reach the gateway (a test).
- [x] A gateway that cannot be reached is `502` with the text `bad gateway`, a timeout is `504` with `gateway timeout`, and a body over 1 MiB is `413` (tests).
- [x] A POST of another media type to the relay path is `415` (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built in Surl.Protocol.Http.UnitLibrary: ObliviousRelayEndpoint, ObliviousRelayHandler, HttpRequestAnswerer.ObliviousRelay.cs, HttpProtocolServer.ObliviousRelays (HTTP/1.x, HTTP/2, h2c). Tests: ObliviousRelayTests (28). Measured with Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary: line 100%, branch 100%, 0 failing members, worst CRAP 10. Not done here: Http3ProtocolServer does not take ObliviousRelays yet; BL-2681 must refuse a relay path equal to the gateway path at start.
## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decision 4: forwarded fields are exactly Host, Content-Type, Content-Length, Connection: close and Accept: message/ohttp-res; no Via or Forwarded added; unreachable gateway 502 (text bad gateway), timeout 504 (text gateway timeout), body over 1 MiB 413; http gateway URLs only (https is a filed follow-on task); a relay path equal to the gateway path is refused at start.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The HTTP server relays sealed Oblivious HTTP requests to a gateway through IOriginConnector, forwarding only the ADR-0215 fields; 502, 504, 413 and 415 answered
