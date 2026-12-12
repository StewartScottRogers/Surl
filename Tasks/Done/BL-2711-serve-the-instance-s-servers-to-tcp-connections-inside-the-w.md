---
id: BL-2711
title: Serve the instance's servers to TCP connections inside the WireGuard tunnel
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2707, BL-2710]
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2711 — Serve the instance's servers to TCP connections inside the WireGuard tunnel

## Goal

The WireGuard server feeds opened packets to a `Surl.TunnelIp` endpoint and sends its outgoing packets back through the session. It exposes, per inner address and port ADR-0219 maps, an `IConnectionListener` whose accepted connections are tunnel TCP connections, ready for the composition to hand to the HTTP server, or any stream server.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. The recipe fetches over HTTP through the tunnel. ADR-0219 (BL-2703) decides the inner address map. BL-2707 carries the data, and BL-2710 makes TCP reliable. The extended server references `Surl.TunnelIp` as a horizontal library under ADR-0219's table row.

The registration with the composition is BL-2713's. Here the listener is tested with a fake protocol server that echoes.

## Acceptance criteria

- [x] A test initiator handshakes, opens a TCP connection to the mapped inner port inside the tunnel, writes `GET / HTTP/1.1`, and reads the echo server's reply out of transport data messages.
- [x] A SYN to an unmapped inner port gets RST through the tunnel (a test).
- [x] Stopping the server ends every tunnel connection and its session (a test).
- [x] Each tunnel connection is accepted with a client endpoint naming the peer's inner address, so the exchange events show it (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built: `WireGuardTunnel` (server + `TunnelEndpoint`, cryptokey routing both ways), `TunnelListenerFactory` / `TunnelConnectionListener`, `WireGuardPeer.ClientAddress`, `drop` and `delay` faults on transport data (`stage=command`, command `receive`/`send`), `EndSessions`, and `TunnelEndpoint.AbortConnections` in Surl.TunnelIp. Measured with Measure-CodeQuality.ps1: WireGuard 100% line, 100% branch, worst CRAP 7; TunnelIp 100%/100%, worst CRAP 9. MTU clamping needs nothing (the endpoint's MSS is the MTU less 40). The passive keepalive is filed as BL-2842. Limit: two clients that both may use any address share replies (the first configured gets them).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: this task builds TunnelListenerFactory and the by-address rule, the cryptokey check and the drop and delay faults; three criteria added. Datagram listeners, IPv6 and TLS are BL-2790, BL-2791 and BL-2792.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Tunnel, listener factory, faults and stop built; passive keepalive filed as BL-2842.
- 2026-12-11: Doing -> Done. WireGuard tunnel serves TCP listeners inside the tunnel: cryptokey-routed endpoint, TunnelListenerFactory, drop/delay faults, stop ends connections and sessions
