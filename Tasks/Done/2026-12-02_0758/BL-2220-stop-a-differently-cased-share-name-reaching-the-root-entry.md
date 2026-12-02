---
id: BL-2220
title: Stop a differently cased share name reaching the root entry on a case-insensitive disk
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-11-28
completed: 2026-12-02
---
# BL-2220 — Stop a differently cased share name reaching the root entry on a case-insensitive disk

## Goal

With a share `team` and a root on a case-insensitive disk, `/TEAM` reaches neither the share nor the root's own entry `team`.

## Context

ADR-0102 decision 2.1 keeps the root entry a share shadows unreachable over every protocol. `ContentStore.Map`
looks a first segment up among the share names ordinally, so on Windows or macOS `/TEAM` maps to `<root>/TEAM`,
which the disk reads as the shadowed `<root>/team`. For a caller denied the share it also differs from a missing
name: `/team` leads to `<root>/.surl/hidden-share-names` (ADR-0194) and `/TEAM` to the root. Decide what such a
name answers and record it in an ADR. Found while working BL-2137; read from the source, not run.

## Acceptance criteria

- [x] A `Surl.Content.UnitTests` test over a case-insensitive file-system seam shows `/TEAM` does not read, list or change the root entry `team`.
- [x] An ADR records what a differently cased share name answers and why.

## Notes

- Decided (ADR-0197): a first segment equal to a share name ignoring case, but not exactly, maps into `.surl/hidden-share-names` for every caller on every disk. Chosen over probing the disk for case-insensitivity so the answer is the same on all platforms and the seam gains nothing. Cost: on a case-sensitive disk a root entry `TEAM` beside share `team` is unreachable too.
- Test: `ContentStoreTests.ADifferentlyCasedShareName_OnACaseInsensitiveDisk_...` with the new `UnitTestCaseInsensitiveContentFileSystem` fake. Fast tests for Surl.Content: 790 passed.

## Log

- 2026-11-28: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. A differently cased share name now answers as a missing root name and never reaches the root entry the share shadows (ADR-0197)
