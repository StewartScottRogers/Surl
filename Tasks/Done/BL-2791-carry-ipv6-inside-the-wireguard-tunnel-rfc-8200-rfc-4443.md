---
id: BL-2791
title: Carry IPv6 inside the WireGuard tunnel (RFC 8200, RFC 4443)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2711]
touches: [Protocols/Proxy/Surl.TunnelIp.UnitLibrary, Protocols/Proxy/Surl.TunnelIp.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2791 — Carry IPv6 inside the WireGuard tunnel (RFC 8200, RFC 4443)

## Goal

`Surl.TunnelIp` reads and writes IPv6 packets (no extension headers beyond what ADR-0219 names), with TCP, UDP and ICMPv6 echo over them, so a client whose tunnel address is IPv6 works.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. The Curl port's client uses an IPv4 or IPv6 interface address, so the peer needs both. The TCP state machine is shared with IPv4; what changes is the header, the pseudo-header checksum (RFC 8200 section 8.1), ICMPv6 echo and destination-unreachable (RFC 4443), and a fixed 1280-byte minimum MTU rule. A packet with a Next Header that is not TCP, UDP or ICMPv6, a fragment header or a hop-by-hop option is dropped, as the Curl port's client drops them. Neighbour discovery is not needed (the tunnel is point to point). `--wireguard-address` and `--wireguard-peer` accept IPv6 addresses once this lands; the options task (BL-2712) refuses them until then.

## Acceptance criteria

- [x] A hand-written IPv6 TCP SYN to a listened port gets a SYN-ACK with the right pseudo-header checksum, and a full HTTP-shaped exchange completes over IPv6 (tests).
- [x] An ICMPv6 echo request gets an echo reply with a valid checksum (a test).
- [x] A fragment header, an extension header and a bad checksum are each a named result (tests).
- [x] `WireGuardPeer` and `WireGuardTunnel` accept IPv6 addresses (tests in `WireGuardTunnelTests`). The options (`--wireguard-address`, `--wireguard-peer`) are BL-2712's and are still in Backlog, so there is no refusal to remove and no `WireGuardOptionTests`; BL-2712 must accept IPv6 addresses (see Notes).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.TunnelIp.UnitLibrary` stays at 100% line and branch coverage.

## Notes

- 2026-12-11: `TunnelEndpoint` speaks the family of its own address (IPv4 or IPv6) and reads by the version nibble. IPv6: `Ipv6PacketReader`/`Ipv6PacketWriter`, `Icmpv6Messages` (echo reply 129, port unreachable type 1 code 4, quote cut to 1280 bytes), the 40-byte pseudo-header in `TransportPseudoHeader` (shared with IPv4), a UDP checksum of 0 refused (RFC 8200 8.1), MTU at least 1280 (MSS = MTU - 60). Fragment header, hop-by-hop, routing, destination options and authentication headers are `Ipv6Rejected` with `Ipv6ReadOutcome`; other Next Headers are `ProtocolNotSupported`. `AddressNotIpv4` outcomes were renamed `AddressesNotOneFamily`. `WireGuardPeer` takes an IPv6 client address and `WireGuardTunnel` routes by an IPv6 inner source. The peer's default send segment size without an MSS option stays 536 over IPv6 (RFC 6691 would allow 1220; smaller is safe).
- Measured with Measure-CodeQuality.ps1: Surl.TunnelIp.UnitLibrary line 100, branch 100, worst CRAP 9; Surl.Extended.Protocol.WireGuard.UnitLibrary line 100, branch 100, worst CRAP 7. For BL-2712: accept IPv6 literals for `--wireguard-address` and `--wireguard-peer`; the library no longer refuses them.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. IPv6 inside the WireGuard tunnel: Ipv6 reader/writer, ICMPv6 echo and port unreachable, IPv6 pseudo-header for TCP/UDP, WireGuardPeer and WireGuardTunnel accept IPv6
