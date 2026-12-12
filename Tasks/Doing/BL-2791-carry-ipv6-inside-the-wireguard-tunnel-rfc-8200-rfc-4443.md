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
completed:
---
# BL-2791 — Carry IPv6 inside the WireGuard tunnel (RFC 8200, RFC 4443)

## Goal

`Surl.TunnelIp` reads and writes IPv6 packets (no extension headers beyond what ADR-0219 names), with TCP, UDP and ICMPv6 echo over them, so a client whose tunnel address is IPv6 works.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. The Curl port's client uses an IPv4 or IPv6 interface address, so the peer needs both. The TCP state machine is shared with IPv4; what changes is the header, the pseudo-header checksum (RFC 8200 section 8.1), ICMPv6 echo and destination-unreachable (RFC 4443), and a fixed 1280-byte minimum MTU rule. A packet with a Next Header that is not TCP, UDP or ICMPv6, a fragment header or a hop-by-hop option is dropped, as the Curl port's client drops them. Neighbour discovery is not needed (the tunnel is point to point). `--wireguard-address` and `--wireguard-peer` accept IPv6 addresses once this lands; the options task (BL-2712) refuses them until then.

## Acceptance criteria

- [ ] A hand-written IPv6 TCP SYN to a listened port gets a SYN-ACK with the right pseudo-header checksum, and a full HTTP-shaped exchange completes over IPv6 (tests).
- [ ] An ICMPv6 echo request gets an echo reply with a valid checksum (a test).
- [ ] A fragment header, an extension header and a bad checksum are each a named result (tests).
- [ ] `--wireguard-address` and `--wireguard-peer` accept IPv6 addresses, and BL-2712's refusal is removed (a test in `WireGuardOptionTests`).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.TunnelIp.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
