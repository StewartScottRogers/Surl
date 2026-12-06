---
id: BL-2380
title: Name a test, not a task, in each Covered by cell of the OciRegistry matrix
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/OciRegistry.md]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2380 — Name a test, not a task, in each Covered by cell of the OciRegistry matrix

## Goal

No "Covered by" cell in `Documentation/Conformance/Extended/OciRegistry.md` names a task; each names the test(s) that cover the row.

## Context

Split from BL-2372 (2026-12-04), which brought the roadmap up to date and found the extended matrices' "Covered by" cells still naming tasks. In this file 73 table rows mention a `BL-` ID. For each, find the covering test in the `Surl.Extended.Protocol.OciRegistry` `.UnitTests` project (or an `Integration` test) with `grep`, and write its class and method name in the cell. A row whose behaviour is another library's (the bus, `Surl.WebSocket`, `ImplicitTlsSchemeServer`) names the test there. Never guess a test name; a row no test covers is reported in Notes, not claimed. Task IDs may stay in prose that explains history, but not as what covers a row.

## Acceptance criteria

- [x] Every table row in `Documentation/Conformance/Extended/OciRegistry.md` whose "Covered by" cell named a task now names a test, and `grep` finds each named test.
- [x] Rows no test covers are listed in Notes.

## Notes

All 157 `Class.Method` names in the matrix were checked to exist in the test projects. Rows no test covers, now marked UNCOVERED in the matrix and filed as BL-2389: `OCI:Surl-Store-2` (temporary-file rewrite and single writer; the unparseable-index half is covered), `OCI:Surl-Store-4` (restart under `--directory`), `OCI:Surl-Store-8` (staging location and stale-staging removal; the row names `.surl/objects/uploads/oci-<id>/` but the library stages at `<name>/blobs/oci-upload-<id>`), `OCI:Surl-PullManifests-1` (`Accept` ignored), `OCI:Surl-Tls-1` (TLS-SRP route only; the rest is covered).

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. OciRegistry matrix Covered by cells name tests; 5 uncovered rows marked and filed as BL-2389
