---
id: BL-3212
title: Refuse a WebDAV COPY whose source link holds the destination
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.WebDav.UnitLibrary/CopyMoveAnswerer.cs, Protocols/Http/Surl.WebDav.UnitTests/PeerLinkCopyIntoItselfTests.cs, Protocols/Http/Surl.WebDav.UnitLibrary/CLAUDE.md, Foundation/Surl.Content.UnitLibrary/ContentStore.Overlap.cs, Foundation/Surl.Content.UnitLibrary/CLAUDE.md, Foundation/Surl.Content.UnitTests/ContentStorePlacesOverlapTests.cs]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3212 — Refuse a WebDAV COPY whose source link holds the destination

## Goal

A WebDAV `COPY` of a directory link whose target holds the destination is refused instead of copying into itself.

## Context

Noticed while working BL-3188 (2026-12-31): such a `COPY` keeps copying until the 64-level limit (ADR-0242, `CopyMoveAnswerer`). Check what the same case does with a plain folder and RFC 4918 section 9.8.

## Acceptance criteria

- [x] A test sends that `COPY`, sees the refusal and finds nothing created; `dotnet build -warnaserror` and the fast tests are clean.

## Notes

A plain folder COPY or MOVE into itself was already 403 (request paths compared; RFC 4918 section 9.8.5). Through a
peer-made link it copied into itself up to the depth limit (207). `ContentStore.DoPlacesOverlap` now compares where the
two really lie, both ways, so a copy over the link's own target is refused too (it deleted the source first). Coverage
of Surl.WebDav and Surl.Content measured: 0 failing members.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. A WebDAV COPY or MOVE that goes into itself through a peer-made link is refused with 403 and nothing is made
