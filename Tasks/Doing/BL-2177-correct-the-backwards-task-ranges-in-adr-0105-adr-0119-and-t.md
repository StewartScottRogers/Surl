---
id: BL-2177
title: Correct the backwards task ranges in ADR-0105, ADR-0119 and the upstream pass-rate document
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0105-how-the-kafka-broker-answers-kafka-and-kafkas.md, Documentation/Planning/Decisions/ADR-0119-how-the-signalr-server-answers-signalr-and-signalrs.md, Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md, Documentation/Planning/Decisions/ADR-0148-how-the-google-cloud-storage-server-answers-the-json-api.md]
requirement: none
created: 2026-11-28
completed:
---
# BL-2177 — Correct the backwards task ranges in ADR-0105, ADR-0119 and the upstream pass-rate document

## Goal

Every task range in the three documents named under Context names the tasks its sentence means, lowest ID first, and
ADR-0148 decision 9 says truly which projects its tasks changed.

## Context

Noticed while working BL-2160 on 2026-11-28, which corrected the same fault in three other files. The cause is
`task-board.ps1 dedupe` renumbering one end of a range (BL-2161 is about the script).

- ADR-0105 line 372 has `BL-702 to BL-699`; the codec builds are BL-698, BL-699 and BL-702 by their titles.
- ADR-0119 line 337 has `BL-757 to BL-756`; the ADR's own lines 9-10 say which tasks it means.
- `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md` line 183 has `BL-899 to BL-897`. A renumber commit moved
  BL-894 to BL-899, so check the tasks one by one.
- ADR-0148 decision 9 opens "Each task is one library", the GoogleCloudStorage one. BL-1044 changed `Surl.Cli` and the
  matrix (commit `c7e4dbbab`), and BL-1045 also changed `Surl.Content` (commit `3e6eb41d9`).

## Acceptance criteria

- [ ] No `BL-<a> to BL-<b>` in ADR-0105, ADR-0119 or the pass-rate document has `b` lower than `a`.
- [ ] Each corrected reference names only tasks that exist on the board and that did the work the sentence describes.
- [ ] ADR-0148 decision 9 names the tasks that changed a project other than the GoogleCloudStorage library.

## Notes

## Log

- 2026-11-28: Created.
- 2026-12-02: Backlog -> Doing.
