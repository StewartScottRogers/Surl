---
id: BL-2290
title: Document choosing stores for reset, snapshot and restore
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2293, BL-2287, BL-2288, BL-2289]
touches: [README.md, Documentation/Wiki/Surl-As-A-Stand-In.md, Documentation/Wiki/Glossary.md, Documentation/Product/Requirements.md]
requirement: FR-061
created: 2026-11-29
completed: 2026-12-02
---
# BL-2290 — Document choosing stores for reset, snapshot and restore

## Goal

The root README, the stand-in wiki page, the glossary and FR-061 describe a reset, snapshot and restore of chosen
stores on all three hosts as built.

## Context

ADR-0195. Written on 2026-11-29, FR-061 states this as intent with the task IDs BL-2291, BL-2292, BL-2293, BL-2287, BL-2288, BL-2289 and BL-2290. Read the code
those tasks built before writing. The places: the README's "Using Surl from a test suite or an AI agent" section and
its "Reset, snapshot and restore" row; "Controlling: seed, reset, snapshot, restore" and the control endpoint and
`surl-mcp` sections of `Documentation/Wiki/Surl-As-A-Stand-In.md`, which says that with `DataDirectory` set reset and
snapshot throw; the glossary's `snapshot` entry; FR-061.

Stand-in: tells a test author how to control one store, and which stores a data directory leaves controllable.

## Acceptance criteria

- [x] `Surl-As-A-Stand-In.md` shows how each of the three hosts names stores, the store names, which stores refuse on disk, and that mail follows the accounts when one of the two is named.
- [x] It no longer says, or reads as saying, that every reset and snapshot is refused on a server with a data directory.
- [x] The glossary's `snapshot` entry says a snapshot may hold a chosen set of stores.
- [x] The README's reset text says a set of stores may be named and links the wiki page.
- [x] FR-061 states the chosen-set behaviour as built, names the tasks that built it and cites its tests, with no "not built" sentence left.

## Notes

- Docs only, no code: wiki gains "Choosing the stores" (names per host, refusals on disk, mail follows accounts); README, glossary and FR-061 updated. No ADR needed beyond ADR-0195.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. README, wiki, glossary and FR-061 describe choosing stores for reset, snapshot and restore as built
