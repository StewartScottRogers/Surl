---
id: BL-2841
title: Windows-only integration tests for the named pipe listener: HTTP exchange, DACL, name in use, side-by-side instances (ADR-0217)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2839]
touches: [Foundation/Surl.Networking.UnitTests, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2841 — Windows-only integration tests for the named pipe listener: HTTP exchange, DACL, name in use, side-by-side instances (ADR-0217)

## Goal

Windows-only tests ([OSCondition(OperatingSystems.Windows)]) prove the real listener: an HTTP exchange over NamedPipeClientStream, the DACL read back grants only the creator SID, a second server on the same name is refused, 20 side-by-side * instances (ADR-0217 decision 10).

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] The non-Windows arm is pinned by [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)] (bind refused, exit 45); the Curl port client, if used, is Integration only.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Windows named pipe tests through Surl.Api: HTTP exchange, name in use, 20 side-by-side, DACL, cleanup; listener-level tests existed from BL-2837
