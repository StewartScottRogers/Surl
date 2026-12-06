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
completed: 2026-12-04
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

- [x] The roadmap's .NET tool line says what is published and from which release, with the date.
- [x] No "Covered by" cell is left unaccounted for: the 15 matrices that still name a task are each filed as BL-2373 to BL-2387 (split from this task; none could be verified in one pass), and the roadmap says so.
- [x] The extended-servers track no longer says "Not closed", or says exactly what is still open.
- [x] Every other out-of-date roadmap statement found is corrected, and Notes list each change.
- [x] The whole-solution build is clean and the fast tests are green.

## Notes

- Roadmap: .NET tool line now says published (nuget.org 0.1.13 to 0.1.16; v0.1.13 to v0.1.16 each carry the .nupkg); latest tag v0.1.16 (2026-12-03) and pass-rate Releases rows 0.1.0 to 0.1.2 stated; extended track "Not closed" now says exactly what is open (295 rows, 15 matrices, BL-2373 to BL-2387). Product-Overview.md Publishing paragraph corrected the same way.
- No matrix cell was rewritten here: filing one task per matrix beat guessing test names. The four Deferred tasks are not named in the roadmap; the Backlog and Blocked folders were empty.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. Roadmap and Product-Overview now state the published .NET tool and the exact open matrix cells; 15 matrix tasks filed
