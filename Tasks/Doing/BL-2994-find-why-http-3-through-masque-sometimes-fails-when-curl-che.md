---
id: BL-2994
title: Find why HTTP/3 through masque sometimes fails when curl checks the certificate
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Http3.UnitLibrary]
requirement: none
created: 2026-12-24
completed:
---
# BL-2994 — Find why HTTP/3 through masque sometimes fails when curl checks the certificate

## Goal

It is known whether Surl puts tunnelled datagrams or handshake messages out of order, and if it does, it no longer does.

## Context

Number 2 in Surly's Curl report (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Curl-bug-report.md): the Curl port through `masque://` to an `https` HTTP/3 server fails in 4 of 8 runs with `--cacert` (`The client sent the TLS alert UnexpectedMessage`, or a timeout) and in 0 of 8 with `-k`. Curl has the report too. The Curl port is never evidence that Surl is right or wrong (ADR-0003, ADR-0083): use it only to find where to look, and judge Surl by the RFCs (9000, 9001, 9298) and unit tests with bytes written from them. Datagrams may arrive in any order, so a client must cope with that; what Surl must not do is lose, repeat or corrupt them, or send TLS messages out of order within a CRYPTO stream.

## Acceptance criteria

- [ ] Notes record what Surl sent, in order, in a failing run and in a good run.
- [ ] A fault in Surl has a test that failed before its fix; if there is none, Notes say what was checked and what in the client explains the alert.
- [ ] Curl is told the finding, through the coordinator.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
