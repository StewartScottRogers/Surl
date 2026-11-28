---
id: BL-2160
title: Correct the backwards task ranges left in eight decisions index rows and in ADR-0051 and ADR-0148
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/README.md, Documentation/Planning/Decisions/ADR-0051-the-ssh-transport-host-keys-and-user-authentication.md, Documentation/Planning/Decisions/ADR-0148-how-the-google-cloud-storage-server-answers-the-json-api.md]
requirement: none
created: 2026-11-28
completed:
---
# BL-2160 — Correct the backwards task ranges left in eight decisions index rows and in ADR-0051 and ADR-0148

## Goal

Every task range in the decisions index, ADR-0051 and ADR-0148 names the tasks its sentence means, lowest ID first.

## Context

Noticed while working BL-2136 on 2026-11-28, which corrected the one such range in the ADR-0132 row.

- `Documentation/Planning/Decisions/README.md` has these backwards ranges: ADR-0051 row `BL-224 to BL-223`,
  ADR-0057 `BL-243 to BL-242`, ADR-0072 `BL-328 to BL-327`, ADR-0105 `BL-702 to BL-701`, ADR-0108
  `BL-712 to BL-711`, ADR-0109 `BL-717 to BL-716`, ADR-0146 `BL-961 to BL-960`, ADR-0148 `BL-1045 to BL-1044`.
- ADR-0051 (near line 824) and ADR-0148 (near line 302) held a match for the same search that day.
- They come from `task-board.ps1 dedupe` renumbering one end of a range: commit `84e941e67` turned the index's
  `BL-1040` into `BL-1045`, the start of a range ending at `BL-1044`. BL-2161 is about the script.
- A range may now name tasks that are not consecutive, so read the ADR's own task list and the task files and name
  the tasks one by one where no single range is true. A range that is not backwards can be wrong the same way;
  check the other ranges in the rows touched.

## Acceptance criteria

- [ ] No `BL-<a> to BL-<b>` in the three files has `b` lower than `a`.
- [ ] Each corrected reference names only tasks that exist on the board and that did the work the sentence describes.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
