---
id: BL-3037
title: Bring the requirements and product overview up to the newest proofs
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-3032, BL-3033, BL-3034, BL-3035]
touches: [Documentation/Product/Requirements.md, Documentation/Product/Product-Overview.md, Documentation/Planning/Roadmap.md]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3037 — Bring the requirements and product overview up to the newest proofs

## Goal

The requirements table and the product overview's "What is not proven" say what the tests now prove.

## Context

FR-088 and FR-089 say "Draft ... once built", but `UpstreamCurlListsAWebDavFolderOnSurlTests`,
`UpstreamCurlWritesAWebDavFolderOnSurlTests` and `UpstreamCurlExportsTelemetryToSurlTests` exist (checked 2026-12-26). The
four tasks this one waits on prove more; their Notes name the tests.

## Acceptance criteria

- [x] FR-031, FR-034, FR-035, FR-088, FR-089, NFR-002, NFR-003 and NFR-005 each name their proof, or say exactly what is still missing.
- [x] "What is not proven" lists only what no test or workflow proves.
- [x] Each other `Draft` row is checked against the code, and its reason is true.

## Notes

- Left `Draft`: FR-031, FR-034, FR-035, FR-088 and FR-089 (now `Proven by`). Still `Draft`: FR-060 (reason was false, corrected),
  FR-061, FR-063, FR-064 (reasons checked, unchanged), NFR-002, NFR-003, NFR-005 (reasons rewritten), NFR-006 (unchanged).
- FR-054 and FR-055 no longer say the HTTP/2 and HTTP/3 limits are unmeasured; the overview's LDAP section no longer says no
  test proves any `ldaps` search. Roadmap needed no change.
- Platforms: the WebDAV and OTLP tests passed on `linux-x64` and `osx-arm64` in CI run 52025704649 and on Windows here; the
  BL-3032 to BL-3034 tests have run on Windows only. The 128 conformance tests of the classes cited, run on Windows, all passed.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. Requirements and product overview say what the tests now prove
