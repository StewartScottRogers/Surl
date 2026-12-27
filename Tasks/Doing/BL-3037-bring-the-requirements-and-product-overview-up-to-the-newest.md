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
completed:
---
# BL-3037 — Bring the requirements and product overview up to the newest proofs

## Goal

The requirements table and the product overview's "What is not proven" say what the tests now prove.

## Context

FR-088 and FR-089 say "Draft ... once built", but `UpstreamCurlListsAWebDavFolderOnSurlTests`,
`UpstreamCurlWritesAWebDavFolderOnSurlTests` and `UpstreamCurlExportsTelemetryToSurlTests` exist (checked 2026-12-26). The
four tasks this one waits on prove more; their Notes name the tests.

## Acceptance criteria

- [ ] FR-031, FR-034, FR-035, FR-088, FR-089, NFR-002, NFR-003 and NFR-005 each name their proof, or say exactly what is still missing.
- [ ] "What is not proven" lists only what no test or workflow proves.
- [ ] Each other `Draft` row is checked against the code, and its reason is true.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
