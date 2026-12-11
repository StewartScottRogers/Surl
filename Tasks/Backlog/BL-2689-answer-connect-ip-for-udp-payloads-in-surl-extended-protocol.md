---
id: BL-2689
title: Answer CONNECT-IP for UDP payloads in Surl.Extended.Protocol.Masque (RFC 9484)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2688]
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

- [ ] A CONNECT-IP request gets `200`, `ADDRESS_ASSIGN` and `ROUTE_ADVERTISEMENT` capsules as ADR-0216 decides (tests).
- [ ] An IPv4 UDP packet in a datagram reaches the in-memory UDP target, and the reply returns as an IPv4 UDP packet with correct checksums (a test).
- [ ] A packet outside the scope is handled as ADR-0216 says, and a malformed packet is dropped (tests).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
