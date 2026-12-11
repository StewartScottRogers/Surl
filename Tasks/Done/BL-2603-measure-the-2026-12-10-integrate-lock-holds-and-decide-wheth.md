---
id: BL-2603
title: Measure the 2026-12-10 integrate.lock holds and decide whether ADR-0202 needs changing
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0202-integrate-with-a-short-lock-verify-outside-confirm-inside.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2603 — Measure the 2026-12-10 integrate.lock holds and decide whether ADR-0202 needs changing

## Goal

ADR-0202 gains an amendment that records the lock holds of the 2026-12-10/11 batch, their median and p90, and a decision on whether to change the integration steps.

## Context

ADR-0202 integrates behind `Z:\repos\Surl.lanes\integrate.lock`: verify outside, confirm inside, with a short hold expected. Its rule is that the coordinator times the first 10 integrations. In the batch the coordinator ran on 2026-12-10/11 (BL-2575 to BL-2601, up to 9 lanes at once), the holds grew from under 1 minute to 4-22 minutes:
- Each lane reports its hold time, path (moved or unmoved) and affected-set line in its final report, and in its task's Notes or Log.
- The commit times on `factory/phase-1` show when each push landed.
- Main causes seen:
  - The moved path rebuilt the whole solution (one build took 9 m 23 s with seven lanes building at once).
  - `Test-AffectedProjects.ps1` often widened to the full suite.
  - Shared files conflicted on rebase: `PeerDisclosureCoverageTests.cs`, the `KnownHits` table and ADR-0207. Each conflict forced an abort and a fresh wait.
- Retrying every 20 seconds gave no order. BL-2581 waited about an hour until the coordinator asked the other lanes to stand down.
- Coordinator claim pushes made outside the lock moved origin under a lane that held it.

Options to weigh, measured against these numbers: a FIFO ticket queue instead of bare retries; fewer lanes when many tasks share a file; the coordinator taking the lock for its own pushes; a cap on the moved path's in-lock work (for example rebasing and rerunning only when the rebase touches the lane's own projects).

## Acceptance criteria

- [x] A table in an ADR-0202 amendment lists each integration of the batch: task, lock wait, hold, path, and affected-set size, from the lanes' reports and the git log.
- [x] The amendment states the median and p90 hold and wait, and names the three biggest causes, with evidence.
- [x] The amendment decides, marked "Decided by Claude under Stewart's delegation", whether the integration steps change. If they do, it files one task per change with `task-board.ps1 new`, and `.claude/commands/task-run.md`'s "Integration steps" block is updated in the same task or a filed one.

## Notes

ADR-0202 Amendment 1 holds the table, median and p90, causes and decision. Median hold 243 s, p90 720 s; median wait 480 s, p90 2400 s (estimates, unknowns left out). Filed BL-2604, BL-2605, BL-2606.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0202 Amendment 1 records the batch's lock holds (median 243 s, p90 720 s), causes and decision; BL-2604 to BL-2606 filed
