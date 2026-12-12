---
id: BL-2882
title: Serve datagram listen URLs on the MASQUE address inside the CONNECT-IP tunnel (UDP ports)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2800]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2882 — Serve datagram listen URLs on the MASQUE address inside the CONNECT-IP tunnel (UDP ports)

## Goal

A datagram listen URL whose host is the MASQUE proxy address (for example tftp or dns) is served to UDP datagrams sent inside a CONNECT-IP tunnel.

## Context

BL-2800 serves TCP only (MasqueTunnelListeners.StartDatagramListenerAsync refuses with AddressNotAvailable, and UDP to the proxy address is answered ICMP port unreachable). Follow BL-2790 (WireGuard UDP ports) and Surl.TunnelIp TunnelEndpoint.ListenUdp: one queue of flows per bound UDP port fed by every session, a port space apart from TCP, port 0 from 49152.

## Acceptance criteria

- [x] A UDP datagram to a bound port inside the tunnel reaches the server as a flow and its reply comes back as an IP packet (a test, IPv4 and IPv6); UDP to an unbound port stays ICMP port unreachable (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Datagram listen URLs on the MASQUE address are served inside CONNECT-IP tunnels as UDP ports (IPv4 and IPv6); Masque library 100% line and branch
