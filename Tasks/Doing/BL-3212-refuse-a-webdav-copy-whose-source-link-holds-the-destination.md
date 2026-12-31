---
id: BL-3212
title: Refuse a WebDAV COPY whose source link holds the destination
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.WebDav.UnitLibrary/CopyMoveAnswerer.cs, Protocols/Http/Surl.WebDav.UnitTests/CopyMoveAnswererTests.cs]
requirement: none
created: 2026-12-31
completed:
---
# BL-3212 — Refuse a WebDAV COPY whose source link holds the destination

## Goal

A WebDAV `COPY` of a directory link whose target holds the destination is refused instead of copying into itself.

## Context

Noticed while working BL-3188 (2026-12-31): such a `COPY` keeps copying until the 64-level limit (ADR-0242, `CopyMoveAnswerer`). Check what the same case does with a plain folder and RFC 4918 section 9.8.

## Acceptance criteria

- [ ] A test sends that `COPY`, sees the refusal and finds nothing created; `dotnet build -warnaserror` and the fast tests are clean.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
