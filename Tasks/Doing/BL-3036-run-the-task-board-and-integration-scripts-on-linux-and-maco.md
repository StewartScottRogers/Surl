---
id: BL-3036
title: Run the task board and integration scripts on Linux and macOS
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/skills/task-board, Test-ComputerSetup.ps1, Test-AffectedProjects.ps1, Get-AffectedProjects.ps1, Documentation/Wiki/New-Computer.md, .github/workflows/board-scripts.yml]
requirement: none
created: 2026-12-26
completed:
---
# BL-3036 — Run the task board and integration scripts on Linux and macOS

## Goal

The requirements table and the product overview's "What is not proven" say what the tests now prove.

## Context

FR-088 and FR-089 say `Draft … once built`, but `UpstreamCurlListsAWebDavFolderOnSurlTests`, `UpstreamCurlWritesAWebDavFolderOnSurlTests` and `UpstreamCurlExportsTelemetryToSurlTests` exist (checked 2026-12-26). The four tasks this one waits on prove more; their Notes name the tests.

## Acceptance criteria

- [ ] FR-031, FR-034, FR-035, FR-088, FR-089, NFR-002, NFR-003 and NFR-005 each name their proof, or say exactly what is still missing.
- [ ] "What is not proven" lists only what no test or workflow proves.
- [ ] Each other `Draft` row is checked against the code, and its reason is true.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
