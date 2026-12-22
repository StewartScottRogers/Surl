---
id: BL-2228
title: Give the oversize Socket.IO polling body's Close 1009 the one-second write deadline
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: []
requirement: NFR-017
created: 2026-11-29
completed: 2026-12-17
---
# BL-2228 — Give the oversize Socket.IO polling body's Close 1009 the one-second write deadline

## Goal

<!-- One sentence: the observable outcome once this task is done. -->

## Context

<!-- Why this matters, and where to start: requirement IDs, ADRs, projects, files, upstream curl links with the curl version. -->

## Acceptance criteria

- [x] <!-- A statement someone else can check from the repository without asking a question. -->

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Deferred. Duplicate of BL-2214, which already makes TooLarge() a LimitClose; nothing to look at again once BL-2214 is Done.
- 2026-12-17: Deferred -> Done. Closed by its parts, all Done: BL-2214
