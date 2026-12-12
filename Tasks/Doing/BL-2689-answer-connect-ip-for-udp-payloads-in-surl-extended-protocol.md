---
id: BL-2689
title: Answer CONNECT-IP for UDP payloads in Surl.Extended.Protocol.Masque (RFC 9484)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2688, BL-2708]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2689 — Answer CONNECT-IP for UDP payloads in Surl.Extended.Protocol.Masque (RFC 9484)

## Goal

The MASQUE proxy does the following for `:protocol` `connect-ip`:
- answers it;
- assigns the client an address with `ADDRESS_ASSIGN`;
- advertises routes with `ROUTE_ADVERTISEMENT`;
- relays the IP packets ADR-0216's scope covers (UDP over IPv4 and IPv6) through the datagram seam;
- answers other packets as ADR-0216 decides.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6 asks for CONNECT-IP beside CONNECT-UDP. ADR-0216 (BL-2684) fixes the scope. BL-2688 built CONNECT-UDP.

Oracle: specification (ADR-0210):
- RFC 9484 sections 3 (the URI template), 4.7 (the capsules `ADDRESS_ASSIGN`, `ADDRESS_REQUEST` and `ROUTE_ADVERTISEMENT`) and 6 (IP packets in HTTP Datagrams);
- RFC 791 and RFC 8200 headers, and RFC 768 for UDP.

Packet bytes in tests are written by hand from those.

## Acceptance criteria

- [ ] A CONNECT-IP request gets `200`, `ADDRESS_ASSIGN` with `10.78.0.2` and `ROUTE_ADVERTISEMENT` for the ranges the allowed-target rule admits, scoped by the request's `target` and `ipproto` (ADR-0216 decision 5; tests). An `ADDRESS_REQUEST` is answered as RFC 9484 section 4.7 requires; Notes says how.
- [ ] An IPv4 UDP packet in a datagram reaches the in-memory UDP target, and the reply returns as an IPv4 UDP packet with correct checksums (a test).
- [ ] ICMP echo to `10.78.0.1` gets an echo reply, a UDP packet to a refused destination or a 65th flow gets ICMP destination unreachable code 13, TTL 1 gets time exceeded, TCP gets code 13 and another protocol code 2, and an ICMP error gets no ICMP error (tests).
- [ ] A malformed packet, a fragment and a wrong source address are dropped (tests).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0216 (BL-2684) decided: scope is IPv4 UDP relay and ICMP echo with ICMP answers for the rest (decision 5), IPv4 only (IPv6 is BL-2799); packet codecs come from `Surl.TunnelIp`, so it depends on BL-2708; addresses are `10.78.0.1` and `10.78.0.2` in a record of the library until BL-2797 adds the options.
- 2026-12-11: Backlog -> Doing.
