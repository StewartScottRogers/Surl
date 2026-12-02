---
id: BL-2224
title: Stop the served root's last write time telling a hidden share's name from a missing one
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-11-28
completed:
---
# BL-2224 — Stop the served root's last write time telling a hidden share's name from a missing one

## Goal

The last write time the root reports changes the same way after a denied caller writes a hidden share's name as after a write of a missing name.

## Context

ADR-0194 keeps those writes in `<root>/.surl/hidden-share-names`. On disk, adding or removing an entry in the root
changes the root directory's last write time, but doing so under a hidden name changes that folder's, so a caller
who stats `/` (SFTP `stat`, FTP `MLST`) before and after can tell. `InMemoryContentFileSystem` keeps a
directory's creation time, so it does not differ there. Found reviewing BL-2137; read from the source, not run.

## Acceptance criteria

- [ ] A `Surl.Content.UnitTests` test over a file-system seam that updates a directory's last write time on change shows the root's time changes the same way for both names.
- [ ] ADR-0194, or an ADR amending it, records the rule.

## Notes

## Log

- 2026-11-28: Created.
- 2026-12-02: Backlog -> Doing.
