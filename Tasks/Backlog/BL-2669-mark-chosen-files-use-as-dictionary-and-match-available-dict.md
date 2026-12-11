---
id: BL-2669
title: Mark chosen files Use-As-Dictionary and match Available-Dictionary requests
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2668]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2669 — Mark chosen files Use-As-Dictionary and match Available-Dictionary requests

## Goal

Given dictionary rules, the HTTP server adds `Use-As-Dictionary` to each dictionary file's answer. For a request it can compress, it finds the dictionary whose SHA-256 the `Available-Dictionary` field names and whose `match` pattern fits the request URL.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) is the design.

The match result is handed to BL-2670's encoder. Until that lands, a match changes no body.

Oracle: specification (ADR-0210), RFC 9842:
- section 2.1: `Use-As-Dictionary` as a Structured Fields dictionary with `match`, `match-dest`, `id` and `type`;
- section 2.2: `Available-Dictionary` as an sf-binary SHA-256;
- section 2.2.2: `Dictionary-ID`;
- the URL Pattern matching section.

Test values are written from the RFC's examples.

## Acceptance criteria

- [ ] A dictionary file's answer carries `Use-As-Dictionary` exactly as configured, serialized as RFC 8941 requires (a test).
- [ ] A request whose `Available-Dictionary` holds the dictionary's SHA-256 and whose path fits `match` finds that dictionary. A wrong hash or a path outside `match` finds none (tests).
- [ ] A malformed `Available-Dictionary` is ignored, never refused, as the RFC says (a test).
- [ ] Without dictionary rules, every answer is as before (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
