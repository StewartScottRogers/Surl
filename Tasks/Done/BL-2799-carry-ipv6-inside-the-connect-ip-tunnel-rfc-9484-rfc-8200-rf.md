---
id: BL-2799
title: Carry IPv6 inside the CONNECT-IP tunnel (RFC 9484, RFC 8200, RFC 4443)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2689, BL-2791]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2799 — Carry IPv6 inside the CONNECT-IP tunnel (RFC 9484, RFC 8200, RFC 4443)

## Goal

CONNECT-IP relays IPv6 UDP packets (and IPv6 `ADDRESS_ASSIGN` and `ROUTE_ADVERTISEMENT`), with ICMPv6 answers for the others.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. ADR-0216 decision 4 builds CONNECT-IP for IPv4 first; BL-2791 adds IPv6 to `Surl.TunnelIp` (RFC 8200, RFC 4443), and the proxy reuses its packet codecs. Oracle: RFC 9484 sections 4.7 and 6, RFC 8200, RFC 4443 (destination unreachable type 1 code 1, echo reply, hop limit exceeded).

## Acceptance criteria

- [x] An IPv6 UDP packet in a datagram reaches the in-memory UDP target and the reply returns as an IPv6 UDP packet with a correct checksum (a test).
- [x] `ADDRESS_ASSIGN` and `ROUTE_ADVERTISEMENT` carry IPv6 as ADR-0216 decision 4 says, and a TCP packet is answered with ICMPv6 destination unreachable, code 1 (tests).
- [x] A malformed IPv6 packet is dropped (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

IPv6 is opt-in through MasqueIpSettings.IsIpv6Enabled (both IPv6 addresses set; DefaultWithIpv6 is the ready-made set), so Default keeps today's IPv4-only behaviour; BL-2797's options set the addresses. The ICMPv6 writers were added to Surl.TunnelIp's Icmpv6Messages (shared library) rather than written twice. Measured: Surl.Extended.Protocol.Masque.UnitLibrary 100% line, 100% branch; Surl.TunnelIp.UnitLibrary 100% line, 100% branch. ADR-0216 decision 5 records the IPv6 answers.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. IPv6 carried inside CONNECT-IP: UDP relay, ICMPv6 answers, address and route capsules; Masque and TunnelIp libraries at 100% line and branch
