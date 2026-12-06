---
id: BL-2422
title: Add the DnsQuery tests for an SOA TTL below MINIMUM and a query at a delegation point
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests, Documentation/Conformance/Extended/DnsQuery.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2422 — Add the DnsQuery tests for an SOA TTL below MINIMUM and a query at a delegation point

## Goal

DnsQuery RFC2308-3-2 and RFC1034-4.3.2-3 are proved in both their halves.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure.

1. **RFC2308-3-2** "the lower of its own TTL and its MINIMUM": every test SOA has its own TTL above MINIMUM. Add `DnsAuthoritativeLookupTests.Answer_MissingName_SoaTtlBelowMinimum_UsesTheSoaTtl` (`$TTL 60`, MINIMUM 300; a missing name's authority SOA has TTL 60).
2. **RFC1034-4.3.2-3** "at or below a delegation": only a name below is tested (`DnsAuthoritativeLookupTests.cs:328-334`). Add `Answer_NameAtADelegation_AnswersAReferralWithGlue` (ask `sub.example.test` A: AA 0, NS in authority, glue in additional).

## Acceptance criteria

- [x] Both tests exist, pass and are cited in their rows.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Both DnsQuery tests added and cited; 32424 fast tests passed
