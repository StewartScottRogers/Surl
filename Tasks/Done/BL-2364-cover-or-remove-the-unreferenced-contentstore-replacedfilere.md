---
id: BL-2364
title: Cover or remove the unreferenced ContentStore.ReplacedFileRefusal
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Surl.Content.UnitLibrary, Surl.Content.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2364 — Cover or remove the unreferenced ContentStore.ReplacedFileRefusal

## Goal

Surl.Content.UnitLibrary meets 100% line and 100% branch coverage again.

## Context

Coverage audit 2026-12-03 (BL-2354, case-only rename of a read-only file): Surl.Content.UnitLibrary
measures 99.96% line and 99.76% branch, one failing member. `ContentStore.ReplacedFileRefusal(IContentFileSystem, string)`
at `Foundation\Surl.Content.UnitLibrary\ContentStore.cs:1112` has 0% line and 0% branch coverage (uncovered line 1112,
both arms of `fileSystem.IsReadOnlyFile(to) ? NotPermitted : Done`). Nothing in the repository calls it:
a grep for `ReplacedFileRefusal` finds only its declaration, so it looks left behind by BL-2354.
Complexity 2, CRAP 6; only the coverage gate fails.

## Acceptance criteria

- [x] Either `ReplacedFileRefusal` is deleted because it is dead, or a caller uses it and a test in Surl.Content.UnitTests pins both arms (read-only destination gives NotPermitted, writable gives Done).
- [x] `powershell -NoProfile -File Measure-CodeQuality.ps1 -Library Surl.Content.UnitLibrary` reports 100% line, 100% branch and 0 failing members.
- [x] No `[ExcludeFromCodeCoverage]` is added.

## Notes

Behaviour of the read-only rename tests from BL-2354 must not change.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Deleted the dead ContentStore.ReplacedFileRefusal; Surl.Content.UnitLibrary reports 0 failing members
