---
id: BL-2754
title: Read and write TLSA records by name in DNS zone files (RFC 6698)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2754 — Read and write TLSA records by name in DNS zone files (RFC 6698)

## Goal

A zone file line `_443._tcp.www IN TLSA 3 1 1 <hex>` loads and is served as a type 52 record. The zone writer (snapshot, `list` operations) writes TLSA records back in that presentation form, not as `TYPE52 \# ...`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 19. Waiting on it: `dane-check-a-certificate-against-tlsa-records` and its C# and agent twins. Today the line is refused at start with exit 37 `an unknown type TLSA`, though the RFC 3597 form `TYPE52 \# 35 <hex>` is served.

The work lands in these files:
- `DnsRecordType.cs` (add `TLSA = 52`);
- `DnsZoneFileReader.cs` and `DnsPresentationReader.cs` (presentation parsing);
- `DnsZoneFileWriter.cs`;
- a `DnsTlsaData` record data type beside `DnsCertificationAuthorityAuthorizationData`.

No option and no ADR are needed: the record is data in the existing zone store, and the extended DNS server is already reachable from all three hosts.

Oracle: specification (ADR-0083): RFC 6698 section 2.1 (wire format: usage, selector, matching type octets, then the association data) and 2.2 (presentation: three decimal fields and hex, which may be split by white space). Test lines and bytes are written from those sections.

## Acceptance criteria

- [x] `_443._tcp.www IN TLSA 3 1 1 <64 hex digits>` loads and is answered to a TLSA query with RDATA `03 01 01` followed by the 32 bytes (a test).
- [x] Hex split by white space and in parentheses across lines loads the same (a test).
- [x] A field above 255, odd-length hex, non-hex, and a missing field each refuse the file with exit 37 and a text naming the line (tests).
- [x] The zone writer writes the record as `TLSA 3 1 1 <hex>`, and that output reads back to the same record (a test).
- [x] The `TYPE52 \# 35 <hex>` form still loads, and as the same record (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. TLSA records read and write by name in DNS zone files (RFC 6698)
