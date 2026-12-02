---
id: BL-2257
title: Check an OCI digest under a hidden share's name as often as under a missing name
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-11-29
completed: 2026-12-02
---
# BL-2257 — Check an OCI digest under a hidden share's name as often as under a missing name

## Goal

The OCI registry's verified-digest cache answers under a hidden share's name as under a missing name.

## Context

ADR-0194 "Still told apart", ADR-0115 Amendment 3. `OciRepository.IndexKeyOf` returns null for any first segment
naming a share, so a denied caller's files under `.surl/hidden-share-names` are hashed on every read. Under a missing
name a passed check is cached against the file's length and last write time, so a file another protocol replaces
keeping both is answered as absent under the hidden name and served under the missing one. `ObjectMetadataIndex`
stamps `<root>/<key>` and refuses keys under `.surl`, so the plain request path cannot be the key: it would stamp the
shadowed root entry. Found planning BL-2221; read from the source, not run.

## Acceptance criteria

- [x] A `Surl.Extended.Protocol.OciRegistry.UnitTests` test shows a denied caller gets the same answer under a hidden share's name and under a missing name for a verified blob replaced with the same length and last write time.
- [x] A test shows a check cached under a hidden share's name never vouches for the share's file or the shadowed root entry.
- [x] ADR-0194's "Still told apart" list no longer names the difference.

## Notes

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. OCI digest check under a hidden share's name now keyed via ObjectMetadataKeyFor and cached as under a missing name; ADR-0115 Amendment 4
