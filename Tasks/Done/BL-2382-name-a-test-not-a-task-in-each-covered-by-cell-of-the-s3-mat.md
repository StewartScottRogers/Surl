---
id: BL-2382
title: Name a test, not a task, in each Covered by cell of the S3 matrix
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/S3.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2382 — Name a test, not a task, in each Covered by cell of the S3 matrix

## Goal

No "Covered by" cell in `Documentation/Conformance/Extended/S3.md` names a task; each names the test(s) that cover the row.

## Context

Split from BL-2372 (2026-12-04), which brought the roadmap up to date and found the extended matrices' "Covered by" cells still naming tasks. In this file 8 table rows mention a `BL-` ID. For each, find the covering test in the `Surl.Extended.Protocol.S3` `.UnitTests` project (or an `Integration` test) with `grep`, and write its class and method name in the cell. A row whose behaviour is another library's (the bus, `Surl.WebSocket`, `ImplicitTlsSchemeServer`) names the test there. Never guess a test name; a row no test covers is reported in Notes, not claimed. Task IDs may stay in prose that explains history, but not as what covers a row.

## Acceptance criteria

- [x] Every table row in `Documentation/Conformance/Extended/S3.md` whose "Covered by" cell named a task now names a test, and `grep` finds each named test.
- [x] Rows no test covers are listed in Notes.

## Notes

All 8 rows covered by tests found with grep; none uncovered. Rows S3:SigV4-QueryString-1, -2, Chunked-1, -4 name tests in Surl.Authentication.UnitTests (AwsSigV4PresignedAndChunkedTests). S3:PutObject-6 names the BadDigest and echo tests (trailer and field checksums).

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. Every Covered by cell in the S3 matrix names a test that exists; no row is uncovered
