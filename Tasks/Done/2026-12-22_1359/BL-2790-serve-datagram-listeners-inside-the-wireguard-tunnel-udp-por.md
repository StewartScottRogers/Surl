---
id: BL-2790
title: Serve datagram listeners inside the WireGuard tunnel: UDP ports and ICMP port-unreachable
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2711]
touches: [Protocols/Proxy/Surl.TunnelIp.UnitLibrary, Protocols/Proxy/Surl.TunnelIp.UnitTests, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2790 — Serve datagram listeners inside the WireGuard tunnel: UDP ports and ICMP port-unreachable

## Goal

Servers whose listen URL names the tunnel address and a datagram transport (`dns`, `tftp`, `coap`) are served inside the WireGuard tunnel: the stack gives them an `IDatagramListener` of tunnel UDP flows, and answers a datagram to a port nobody serves with ICMP port-unreachable.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. BL-2708 reads and writes UDP packets; BL-2711 serves TCP. ADR-0219 decision 5 makes the peer's `TunnelListenerFactory` the listener source by address; this task adds `StartDatagramListenerAsync`, with one flow per remote inner endpoint and the UDP checksum rules of RFC 768 (a zero checksum is accepted from IPv4). Oracle: specification: RFC 768, RFC 792 (destination unreachable, code 3).

## Acceptance criteria

- [x] A datagram from a test initiator through the tunnel to an echoing datagram server comes back, and the flow's `RemoteEndPoint` is the client's inner address and port (a test).
- [x] A datagram to an unserved inner port gets ICMP port-unreachable with the original header and 8 bytes inside (a test).
- [x] A datagram with a bad UDP checksum is dropped (a test).
- [x] Stopping the server ends every flow (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

Design: `UdpStack` (TunnelIp) keeps listeners and flows by (inner address, inner port, local port); `TunnelUdpFlow` is an `IDatagramFlow` (64-datagram inbox, 128 unaccepted flows per listener, 1024 table entries, `MoveToNewLocalPortAsync` from 49152 up for TFTP); `TunnelListenerFactory.StartDatagramListenerAsync` wraps it as `TunnelDatagramListener`; `WireGuardTunnel.DisposeAsync` ends every flow. Port unreachable already existed (RFC 792, header + 8 bytes). Measured 2026-12-12 with Measure-CodeQuality: TunnelIp and WireGuard libraries 100% line, 100% branch, 0 failing members, worst CRAP 9 and 7.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Datagram listeners inside the WireGuard tunnel: UDP flows per inner endpoint, ICMP port unreachable for unserved ports, bad checksums dropped, tunnel disposal ends every flow
