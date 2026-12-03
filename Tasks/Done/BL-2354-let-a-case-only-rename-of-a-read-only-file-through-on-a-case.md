---
id: BL-2354
title: Let a case-only rename of a read-only file through on a case-insensitive file system
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2321]
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2354 — Let a case-only rename of a read-only file through on a case-insensitive file system

## Goal

`ContentStore.RenameEntry` renames a read-only file to its own name in other letter case on a case-insensitive file system, as ADR-0198 decision 2 allows renaming it.

## Context

Found reviewing BL-2321, by reading only: `ContentStore.RenameDestinationRefusal` compares paths
ordinally, so on a case-insensitive disk `/ro.txt` to `/RO.txt` sees a read-only file at the
destination and answers `NotPermitted`. Confirm with a test first
(`UnitTestCaseInsensitiveContentFileSystem` exists in `Surl.Content.UnitTests`).

## Acceptance criteria

- [x] A `ContentStoreTests` test over a case-insensitive file system shows the case-only rename of a read-only file answering `Done`, the file still read-only.
- [x] A rename onto a different read-only file still answers `NotPermitted`.
- [x] The library keeps 100% line and branch coverage.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. A case-only rename of a read-only file now answers Done on a case-insensitive disk
