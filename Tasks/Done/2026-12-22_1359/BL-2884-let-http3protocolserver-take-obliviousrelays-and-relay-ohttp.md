---
id: BL-2884
title: Let Http3ProtocolServer take ObliviousRelays and relay OHTTP over HTTP/3
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3ProtocolServer.cs, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2884 — Let Http3ProtocolServer take ObliviousRelays and relay OHTTP over HTTP/3

## Goal

An `https --http3` listener relays Oblivious HTTP exactly as HTTP/1.x and HTTP/2 already do.

## Context

BL-2680 (ef7a94c76) built the OHTTP relay (ADR-0215) on `HttpProtocolServer`: `ObliviousRelays = [new ObliviousRelayEndpoint(relayPath, gatewayHost, gatewayPort, gatewayPath, connector)]`, served by `ObliviousRelayHandler` and `HttpRequestAnswerer.ObliviousRelay.cs`, tested in `ObliviousRelayTests`. It is wired into HTTP/1.x, HTTP/2 and the `h2c` upgrade, but `Http3ProtocolServer` takes no `ObliviousRelays`, so a relay path on an HTTP/3 listener is served as an ordinary path. The library `CLAUDE.md` records the gap.

## Acceptance criteria

- [x] `Http3ProtocolServer` takes `ObliviousRelays` and serves each relay path through the same `ObliviousRelayHandler`, with the same forwarded fields, refusals (405, 413, 415, 502, 504) and fault rules as HTTP/1.x.
- [x] Tests over HTTP/3 in `Surl.Protocol.Http.UnitTests` prove a sealed request is forwarded with the identity fields stripped and the gateway's answer returned byte for byte, through `InMemoryOriginConnector`.
- [x] The library `CLAUDE.md` no longer lists HTTP/3 as missing.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` reports 100% line and branch, CA1502 at most 10.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. HTTP/3 OHTTP relay was already wired by BL-2681; test now proves stripped forwarding and the gateway body, CLAUDE.md no longer lists HTTP/3 as missing
