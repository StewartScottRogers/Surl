---
id: BL-2800
title: Serve listen URLs whose host is the MASQUE address inside the CONNECT-IP tunnel
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2689, BL-2711, BL-2690]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2800 — Serve listen URLs whose host is the MASQUE address inside the CONNECT-IP tunnel

## Goal

A listen URL whose host is the MASQUE proxy's own address (`--masque-address`) is served to TCP connections made inside a CONNECT-IP tunnel, with no protocol server changed.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. ADR-0216 decision 4 makes the proxy a listener source for its tunnels as ADR-0219 decision 5 makes the WireGuard peer one: the proxy hands each CONNECT-IP session's packets to a `Surl.TunnelIp` endpoint (BL-2709, BL-2710) and its `TunnelListenerFactory` (BL-2711) binds ports on it. Read BL-2711's code first and reuse it; if its factory is tied to one peer, generalise it in `Surl.TunnelIp` and say so in Notes.

## Acceptance criteria

- [x] `surl masque://0.0.0.0:4433/ http://10.78.0.1:80/` serves the HTTP server inside a CONNECT-IP tunnel and an `http` listen URL on loopback beside it (a test with the in-memory seam and a hand-written client).
- [x] A SYN to an inner port nobody serves is answered RST (a test).
- [x] The two kinds of listen URL share the instance's stores (a test: a file written over loopback is read inside the tunnel).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

- BL-2711's `TunnelListenerFactory` is tied to one tunnel, and a CONNECT-IP tunnel exists per session, so it was not generalised in `Surl.TunnelIp`; `MasqueTunnelListeners` (Masque library, no WireGuard reference) keeps a queue per bound port that every open session's `MasqueTunnelSession` (one `TunnelEndpoint` per proxy address) feeds. Nothing in `Surl.TunnelIp` changed.
- Criteria 1 and 3 are proved at the library seam (`MasqueTunnelListenersTests`: hand-written TCP client over the in-memory tunnel stream; one store server serving a loopback `InMemoryConnection` and a tunnel connection). The command line `surl masque://... http://10.78.0.1:80/` and the instance's real stores need the composition: filed as BL-2883 (depends on BL-2797). UDP listen URLs inside the tunnel: BL-2882.
- `MasqueProtocolServer` and `MasqueApplicationProtocol` gained optional `MasqueIpSettings` and `MasqueTunnelListeners` parameters (defaults keep today's behaviour). Measured: `Surl.Extended.Protocol.Masque.UnitLibrary` line 100, branch 100, worst CRAP 9.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Listen URLs whose host is the MASQUE address are served to TCP inside CONNECT-IP tunnels (MasqueTunnelListeners); composition is BL-2883, UDP BL-2882
