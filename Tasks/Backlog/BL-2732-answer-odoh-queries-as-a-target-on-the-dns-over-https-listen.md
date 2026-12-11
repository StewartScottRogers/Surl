---
id: BL-2732
title: Answer ODoH queries as a target on the DNS-over-HTTPS listener
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2731]
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2732 — Answer ODoH queries as a target on the DNS-over-HTTPS listener

## Goal

With ADR-0222's opt-in, the DNS-over-HTTPS handler does two new things:
- serves `GET /.well-known/odohconfigs` as `application/octet-stream` with the configs;
- answers a `POST` of `application/oblivious-dns-message` to the target path by opening the query, answering it from the zones, and sealing the answer.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) is the design, and BL-2731 built the encodings. `DnsOverHttpsHandler` and `DnsQueryAnswerer` are where this lands. The opt-in arrives as constructor data; BL-2734 adds the option.

Oracle: specification (ADR-0083, ADR-0210): RFC 9230 sections 4.2 (target paths and media type), 6 and 7 (errors: `400` for a malformed message, `401` for a key ID it does not hold).

## Acceptance criteria

- [ ] `GET /.well-known/odohconfigs` answers the configs when opted in, and `404` as before when not (tests).
- [ ] A sealed query for a name in the zone gets `200` with `application/oblivious-dns-message`, and the test client opens it to the zone's answer (a test over HTTP/1.1 and one over HTTP/2).
- [ ] A malformed message and an unknown key ID get the RFC's status codes (tests).
- [ ] The event stream shows the name asked and the answer, as ADR-0222 names them (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
