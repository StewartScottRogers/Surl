---
id: BL-2679
title: Serve an OHTTP gateway on the HTTP server that answers inner requests from the same instance
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2678]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2679 — Serve an OHTTP gateway on the HTTP server that answers inner requests from the same instance

## Goal

Given a gateway, the HTTP server does three things:
- serves its key configuration where ADR-0215 says;
- answers `POST` of `message/ohttp-req` at the gateway path by opening it and answering the inner request through the same instance's request answering (files, routes, logins and faults apply);
- returns the result sealed as `message/ohttp-res`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. ADR-0215 (BL-2675) is the design. BL-2678 built the encapsulation.

Stand-in: the inner request appears on the event stream as ADR-0215 decides, so a test can see what the target received without seeing the client.

Oracle: specification (ADR-0210): RFC 9458 sections 5 and 6 (the gateway's answers, `422`-like failures as section 5.2 says, the media types), and section 4.6's response rules.

## Acceptance criteria

- [ ] `GET` of the key configuration answers `application/ohttp-keys` with the gateway's configuration (a test).
- [ ] An encapsulated `GET /hello.txt`, sealed with a test client built from `Surl.ObliviousHttp`, is answered with an encapsulated `200` holding the file (a test).
- [ ] An encapsulated request for a path a route scripts gets the route's answer, and one needing a login without one gets `401`, inside the encapsulation (tests).
- [ ] A request that does not open is answered as RFC 9458 section 5.2 says, and its text never echoes key material (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
