---
id: BL-2390
title: Cover the two uncovered DnsQuery matrix rows with tests
priority: Normal
assignee: Claude
pipeline: protocol
depends-on: []
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests, Documentation/Conformance/Extended/DnsQuery.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2390 — Cover the two uncovered DnsQuery matrix rows with tests

## Goal

Every row of `Documentation/Conformance/Extended/DnsQuery.md` names a covering test, with the two rows BL-2375 found uncovered now proved by tests.

## Context

BL-2375 replaced the task IDs in the DnsQuery matrix with test names and found two rows no test covers: `DnsQuery:RFC6891-6.1.2-1` (unknown EDNS options are ignored: no test sends a query whose OPT carries an option the server does not know, and checks the answer is normal and the option is not echoed) and `DnsQuery:RFC9250-4.3-1` (DoQ may close with `DOQ_EXCESSIVE_LOAD`: `DnsOverQuicErrorCode.ExcessiveLoad` is defined but nothing closes with it or tests it; decide whether the server closes on load, as ADR-0092 says, and test that, or record in the ADR why the stream limit stands in for it). Start in `DnsQueryAnswererTests` and `DnsOverQuicConnectionServerTests` in `Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests`; the specifications are RFC 6891 section 6.1.2 and RFC 9250 section 4.3. When done, replace the two UNCOVERED cells in the matrix with the test names.

## Acceptance criteria

- [x] A test sends a query with an unknown EDNS option and asserts it is ignored; the `DnsQuery:RFC6891-6.1.2-1` row names it.
- [x] `DnsQuery:RFC9250-4.3-1` is covered by a test that closes with `DOQ_EXCESSIVE_LOAD`, or the row is reworded by an ADR that says what the server does instead, and the row names the test or the ADR.
- [x] No "UNCOVERED" cell remains in `Documentation/Conformance/Extended/DnsQuery.md`.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Unknown-EDNS-option test added; DOQ_EXCESSIVE_LOAD row resolved by ADR-0092 amendment 5; no UNCOVERED rows remain
