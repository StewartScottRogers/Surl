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
completed: 2026-11-28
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

- [x] No `BL-<a> to BL-<b>` in the three files has `b` lower than `a`.
- [x] Each corrected reference names only tasks that exist on the board and that did the work the sentence describes.

## Notes

- Corrected, from the ADRs' task lists, the task files and the commits that first wrote each range: ADR-0051 (index
  row and its Consequences) BL-220 to BL-224; ADR-0057 BL-239 to BL-243; ADR-0072 BL-326 to BL-329; ADR-0105
  BL-698 to BL-702; ADR-0108 BL-711 to BL-713; ADR-0109 BL-715 to BL-717; ADR-0146 BL-955 to BL-961; ADR-0148
  (index row and header) BL-1041 to BL-1045.
- ADR-0148's Consequences sentence needed names, not one range: BL-1044 changes `Surl.Cli`, so it now reads
  "BL-1041 to BL-1043 and BL-1045 all change the one GoogleCloudStorage library ... (BL-1044 ... runs after them)".
- Checked 2026-11-28 by script over the three files: 57 `to`/`through` ranges, none backwards, every ID in each
  range on the board. `dotnet build` clean (0 warnings) and the fast tests green.
- Filed BL-2177 for the same fault outside these files (ADR-0105, ADR-0119, the pass-rate document) and for ADR-0148
  decision 9's "Each task is one library". Filed with `task-board.ps1 new` directly, not through `task-planner`, to
  keep the lane inside its time limit.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Every task range in the decisions index, ADR-0051 and ADR-0148 names the tasks its sentence means, lowest ID first.
