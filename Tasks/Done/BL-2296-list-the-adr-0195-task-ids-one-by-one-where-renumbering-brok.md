---
id: BL-2296
title: List the ADR-0195 task IDs one by one where renumbering broke the ID ranges
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0124-surl-is-a-stand-in-for-tests.md, Documentation/Planning/Decisions/ADR-0167-what-a-reset-snapshot-and-restore-do-with-in-progress-object-uploads-and-the-oci-and-mcp-servers-tokens.md, Documentation/Planning/Decisions/ADR-0195-the-hosts-reset-snapshot-and-restore-a-chosen-set-of-stores.md, Documentation/Planning/Decisions/README.md, Tasks/Backlog/BL-2290-document-choosing-stores-for-reset-snapshot-and-restore.md]
requirement: FR-061
created: 2026-11-29
completed: 2026-12-02
---
# BL-2296 — List the ADR-0195 task IDs one by one where renumbering broke the ID ranges

## Goal

Every document that names the tasks of ADR-0195 decision 9 names task IDs that are right to read: no range such as `BL-2291 to BL-2290`.

## Context

Found while working BL-2104 (2026-11-29). Task ID renumbering (`task-board.ps1 dedupe`) rewrote one end of some ID
ranges, so they now run backwards or take in other tasks. ADR-0195 decision 9's table is right: BL-2291, BL-2292,
BL-2293, BL-2287, BL-2288, BL-2289 and BL-2290. Broken ranges seen that day: `BL-2291 to BL-2290` in ADR-0124's
header, ADR-0195's "Acted on by" line, the ADR-0195 row of the decisions `README.md` and BL-2290's Context;
`BL-2292 to BL-2287` in ADR-0167's header and ADR-0195's "Consequences". Check what each sentence meant against
ADR-0195 decision 9 before rewriting it. BL-2076's task file, in `Done`, is left as it is.

## Acceptance criteria

- [x] A search of `Documentation/` and `Tasks/Backlog/` for `BL-2291 to` and `BL-2292 to` finds nothing outside this task's own file.
- [x] Each rewritten sentence lists its task IDs one by one, matching ADR-0195 decision 9.
- [x] The diff changes no other wording.

## Notes

Stand-in: documents only; changes no store, event, seed, reset or fault.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Listed the ADR-0195 task IDs one by one in ADR-0124, ADR-0167, ADR-0195, the decisions README and BL-2290; ADR-0167 and ADR-0195 Consequences name BL-2292, BL-2293 and BL-2287 (the three host surfaces).
