---
id: BL-2372
title: Bring the roadmap's open items and the extended matrices' Covered by up to date
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Roadmap.md, Documentation/Conformance/Extended]
requirement: none
created: 2026-12-04
completed:
---
# BL-2372 — Bring the roadmap's open items and the extended matrices' Covered by up to date

## Goal

Every "not yet", "not built" or "not closed" statement in `Documentation/Planning/Roadmap.md` is true of the repository as it is today, and every "Covered by" cell in `Documentation/Conformance/Extended/*.md` names a test, not a task.

## Context

Stewart asked on 2026-12-04 to work what the roadmap lists as still open. An audit that day found the open items are out of date, not unbuilt:
- Roadmap line ~311, "The `surl` command line as a .NET tool: built (BL-1984, ADR-0191), not yet published ... No tag has run those steps yet (2026-11-27)". In fact nuget.org lists `Surly.Surl.Console` 0.1.15 and 0.1.16, and the Surly book pinned all three packages at 0.1.16 on 2026-12-03 (its master commit 064d65f6). Check `release.yml` and the v0.1.15 and v0.1.16 GitHub releases for what the tag actually attached and pushed.
- Roadmap "Track — Extended servers": "Not closed: a matrix row's 'Covered by' may still name a task." The matrices name 199 BL- IDs, and none is in Backlog, Doing or Blocked. Replace each task named in a "Covered by" cell with the test(s) that cover the row, found in the server's `.UnitTests` project or in the `Integration` tests. Then close the "Not closed" sentence.
- Also check every other "Status", "not yet", "Not built" and dated statement in the roadmap against the board and the code, including the four tasks in `Tasks/Deferred` (all duplicates of Done tasks).

The rule is CLAUDE.md's "say what it does, do what it says": a document says what is true now, and intent is written as intent.

## Acceptance criteria

- [ ] The roadmap's .NET tool line says what is published and from which release, with the date.
- [ ] No "Covered by" cell in `Documentation/Conformance/Extended/*.md` names a task; each names a test that exists (`grep` finds it).
- [ ] The extended-servers track no longer says "Not closed", or says exactly what is still open.
- [ ] Every other out-of-date roadmap statement found is corrected, and Notes list each change.
- [ ] The whole-solution build is clean and the fast tests are green.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
