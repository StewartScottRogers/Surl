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
completed:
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

- [ ] A `Surl.Content.UnitTests` test over a case-insensitive file-system seam shows `/TEAM` does not read, list or change the root entry `team`.
- [ ] An ADR records what a differently cased share name answers and why.

## Notes

## Log

- 2026-11-28: Created.
- 2026-12-02: Backlog -> Doing.
