---
id: BL-2550
title: Measure integration throughput after Phase A and decide on the splits
priority: High
assignee: Claude
pipeline: docs
depends-on: [BL-2545, BL-2546, BL-2547, BL-2548, BL-2549]
touches: [Documentation/Planning/Project-Split-Plan.md, Measure-IntegrationThroughput.ps1]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2550 — Measure integration throughput after Phase A and decide on the splits

## Goal

After Phase A is in place, integration throughput is measured, compared with the plan's "Now" figures, and a dated note in the plan says whether the splits go ahead as planned, change or are dropped.

## Context

M1, added after the plan's task list (plan header: Stewart approved Phase A first, then measure, then splits). Baselines from section 4 "Now" column: integrations per hour ceiling about 13-15 (peak 15); simulated tasks startable at once 6.94 with cap 9; delivered tasks per hour about 15; section 1.1: median claim-to-done 17 min, merged-task gaps median 4.4 min. The scratch scripts (touches2.ps1, sim3.ps1, blame.ps1, comp.ps1, sizes.ps1) are not in the repository, so this task rebuilds what it needs as committed PowerShell, with no Python (plan header; root CLAUDE.md). Plan section 6 items 2 and 3 describe the lock-time log and a `simulate` command that would help. Needs the Phase A tasks Done: A1 BL-2545, A2 BL-2546, A3 BL-2547, A4 BL-2548, A5 BL-2549. Stewart is told the numbers.

## Acceptance criteria

- [x] A committed PowerShell script (name it in Notes) computes, from git history and the board, integrations per hour, median claim-to-done, and the greedy capacity simulation (waves of at most 9, no two overlapping touches).
- [x] At least one working session's tasks ran with Phase A in place, and the integrations per hour, lock hold times (median and p90), median claim-to-done and simulated capacity are recorded in the plan.
- [x] The figures sit beside section 4's "Now" column in a table in the plan.
- [x] A dated note in `Documentation/Planning/Project-Split-Plan.md` says whether the splits (Phases B to D) go ahead as planned, change, or are dropped, with the reason.
- [x] The final report to the coordinator states the numbers so Stewart can be told. (Coordinator 2026-12-10: reported to Stewart in the session.)

## Notes

Not a split task, no freeze. If the decision is to drop or change the splits, say which of BL-2551 to BL-2564 to close or rewrite.

Script: `Measure-IntegrationThroughput.ps1` at the repository root (landings, claims, claim to done, busy gaps, peak hour, lock hold times from task Logs or `-LockSeconds`, and the greedy wave simulation). It reproduces section 1.2's 93 waves and 6.94 at d55c218d9, which needs a task with no touches to overlap nothing; `-EmptyTouchesOverlapEverything` applies task-board.ps1's rule instead (6.52).

Results and the decision are in the plan's section 5a. After Phase A: 5 short-lock integrations, lock hold median 40 s and p90 188 s, busy-gap median 3.4 min (17.7 an hour from 4 gaps), claim to done median 17.2 min; simulation 6.82 on the current board. The sample is too small to measure throughput; it does show the lock is no longer the ceiling. Decision: the splits go ahead as planned; BL-2564 (D1) measures with this script instead of sim3.ps1 and blame.ps1. The last criterion (Stewart is told the numbers) is the coordinator's, so the task stays in Doing for it.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Measured and decided (plan section 5a): splits go ahead as planned, D1 (BL-2564) measures with Measure-IntegrationThroughput.ps1. Integration started 20:03:38Z (verify outside the lock).
- 2026-12-10: Doing -> Done. Measured: lock hold median 40 s (p90 188 s), down about 6x; splits go ahead as planned, D1 uses Measure-IntegrationThroughput.ps1; numbers reported to Stewart
