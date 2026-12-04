---
id: BL-2386
title: Name a test, not a task, in each Covered by cell of the WebTransport matrix
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/WebTransport.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2386 — Name a test, not a task, in each Covered by cell of the WebTransport matrix

## Goal

No "Covered by" cell in `Documentation/Conformance/Extended/WebTransport.md` names a task; each names the test(s) that cover the row.

## Context

Split from BL-2372 (2026-12-04), which brought the roadmap up to date and found the extended matrices' "Covered by" cells still naming tasks. In this file 6 table rows mention a `BL-` ID. For each, find the covering test in the `Surl.Extended.Protocol.WebTransport` `.UnitTests` project (or an `Integration` test) with `grep`, and write its class and method name in the cell. A row whose behaviour is another library's (the bus, `Surl.WebSocket`, `ImplicitTlsSchemeServer`) names the test there. Never guess a test name; a row no test covers is reported in Notes, not claimed. Task IDs may stay in prose that explains history, but not as what covers a row.

## Acceptance criteria

- [x] Every table row in `Documentation/Conformance/Extended/WebTransport.md` whose "Covered by" cell named a task now names a test, and `grep` finds each named test.
- [x] Rows no test covers are listed in Notes.

## Notes

Uncovered (filed as BL-2393): WTH3-3.1-3 and WTH3-3.1-4 (composed server options), WTH3-4-1 (datagram half), RFC9220-3-1 (missing :protocol, :scheme, :authority). Other rows now name Surl.Http3 or Surl.Quic tests.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. WebTransport matrix Covered-by cells name tests; 4 rows UNCOVERED, filed as BL-2393
