---
id: BL-2377
title: Name a test, not a task, in each Covered by cell of the Grpc matrix
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/Grpc.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2377 — Name a test, not a task, in each Covered by cell of the Grpc matrix

## Goal

No "Covered by" cell in `Documentation/Conformance/Extended/Grpc.md` names a task; each names the test(s) that cover the row.

## Context

Split from BL-2372 (2026-12-04), which brought the roadmap up to date and found the extended matrices' "Covered by" cells still naming tasks. In this file 6 table rows mention a `BL-` ID. For each, find the covering test in the `Surl.Extended.Protocol.Grpc` `.UnitTests` project (or an `Integration` test) with `grep`, and write its class and method name in the cell. A row whose behaviour is another library's (the bus, `Surl.WebSocket`, `ImplicitTlsSchemeServer`) names the test there. Never guess a test name; a row no test covers is reported in Notes, not claimed. Task IDs may stay in prose that explains history, but not as what covers a row.

## Acceptance criteria

- [x] Every table row in `Documentation/Conformance/Extended/Grpc.md` whose "Covered by" cell named a task now names a test, and `grep` finds each named test.
- [x] Rows no test covers are listed in Notes.

## Notes

Rows now naming tests: HTTP2-Requests-7, HTTP2-Responses-7, HTTP2-Errors-3, HTTP2-GoAway-1 (shutdown case), HTTP2-Ping-1, HTTP2-Security-2. Uncovered: the `--idle-timeout` and `--max-time` GOAWAY part of HTTP2-GoAway-1; it keeps a task ID, marked UNCOVERED, and follow-up BL-2394 is filed.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. Grpc matrix Covered by cells name tests; idle-timeout/max-time GOAWAY left uncovered, BL-2394 filed
