---
id: BL-2374
title: Name a test, not a task, in each Covered by cell of the Amqp1 matrix
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/Amqp1.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2374 — Name a test, not a task, in each Covered by cell of the Amqp1 matrix

## Goal

No "Covered by" cell in `Documentation/Conformance/Extended/Amqp1.md` names a task; each names the test(s) that cover the row.

## Context

Split from BL-2372 (2026-12-04), which brought the roadmap up to date and found the extended matrices' "Covered by" cells still naming tasks. In this file 3 table rows mention a `BL-` ID. For each, find the covering test in the `Surl.Extended.Protocol.Amqp1` `.UnitTests` project (or an `Integration` test) with `grep`, and write its class and method name in the cell. A row whose behaviour is another library's (the bus, `Surl.WebSocket`, `ImplicitTlsSchemeServer`) names the test there. Never guess a test name; a row no test covers is reported in Notes, not claimed. Task IDs may stay in prose that explains history, but not as what covers a row.

## Acceptance criteria

- [x] Every table row in `Documentation/Conformance/Extended/Amqp1.md` whose "Covered by" cell named a task now names a test, and `grep` finds each named test.
- [x] Rows no test covers are listed in Notes.

## Notes

Rows Security-5.2.1-1 and Surl-Storage-1 now name tests found with grep. Row Security-5.3.1-3 keeps BL-1884 only as history prose in its Requirement cell; its Covered by cell already named tests. No row is uncovered.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. Amqp1 matrix Covered by cells name tests, not tasks
