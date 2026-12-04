---
id: BL-2375
title: Name a test, not a task, in each Covered by cell of the DnsQuery matrix
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/DnsQuery.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2375 — Name a test, not a task, in each Covered by cell of the DnsQuery matrix

## Goal

No "Covered by" cell in `Documentation/Conformance/Extended/DnsQuery.md` names a task; each names the test(s) that cover the row.

## Context

Split from BL-2372 (2026-12-04), which brought the roadmap up to date and found the extended matrices' "Covered by" cells still naming tasks. In this file 85 table rows mention a `BL-` ID. For each, find the covering test in the `Surl.Extended.Protocol.DnsQuery` `.UnitTests` project (or an `Integration` test) with `grep`, and write its class and method name in the cell. A row whose behaviour is another library's (the bus, `Surl.WebSocket`, `ImplicitTlsSchemeServer`) names the test there. Never guess a test name; a row no test covers is reported in Notes, not claimed. Task IDs may stay in prose that explains history, but not as what covers a row.

## Acceptance criteria

- [x] Every table row in `Documentation/Conformance/Extended/DnsQuery.md` whose "Covered by" cell named a task now names a test, and `grep` finds each named test.
- [x] Rows no test covers are listed in Notes.

## Notes

83 rows now name tests (each found by grep; bodies read). Uncovered, listed in the matrix and filed as BL-2390: DnsQuery:RFC6891-6.1.2-1 (unknown EDNS options ignored) and DnsQuery:RFC9250-4.3-1 (DOQ_EXCESSIVE_LOAD close). Weak spots noted in the cells: DoT is not padded (RFC8467-4.1-1 proved for DoH and DoQ), RFC8310-9-1 cites the listener default TLS range.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. DnsQuery matrix names tests, not tasks; 2 uncovered rows filed as BL-2390
