---
id: BL-2708
title: Read and write IPv4 and UDP packets in Surl.TunnelIp (RFC 791, RFC 768, RFC 1071)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2703]
touches: [Protocols/Proxy/Surl.TunnelIp.UnitLibrary, Protocols/Proxy/Surl.TunnelIp.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2708 — Read and write IPv4 and UDP packets in Surl.TunnelIp (RFC 791, RFC 768, RFC 1071)

## Goal

`Protocols/Proxy/Surl.TunnelIp.UnitLibrary` reads and writes IPv4 headers (no options, no fragments, as ADR-0219 scopes it), UDP datagrams, and the RFC 1071 checksums, pseudo-header included. It answers ICMP echo and unreachable as ADR-0219 says. This is the base the user-space TCP builds on.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. Curl's user-space `--wireguard` sends IP packets in the tunnel, so the peer needs an IP endpoint of its own. ADR-0219 (BL-2703) places this library. The CONNECT-IP proxy (BL-2689) writes similar packets; if it later wants this library, that is ADR-0219's and ADR-0216's to reconcile.

Oracle: specification: RFC 791 (IPv4 header), RFC 768 (UDP), RFC 1071 (checksum), RFC 792 (ICMP echo and destination unreachable). Test packets are written by hand from those RFCs.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Protocols/Proxy/`, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row as ADR-0219's amendment gives it.
- [x] A hand-written IPv4 UDP packet parses to its addresses, ports and payload, and the packet the library writes back has valid header and UDP checksums (tests).
- [x] A bad header checksum, a fragment, options and a length mismatch are each a named result (tests).
- [x] An ICMP echo request gets an echo reply with a valid checksum (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: IPv4 only here (IPv6 is BL-2791), datagram listeners on UDP are BL-2790; adds the endpoint and sink shape as a criterion.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Surl.TunnelIp reads and writes IPv4, UDP and ICMP echo and port unreachable; 100% line and branch coverage, 52 tests.
