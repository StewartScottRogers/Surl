---
id: BL-3035
title: Fail a workflow when a library drops below its coverage gates
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/coverage-gate.yml, Documentation/Planning/Decisions/ADR-0233-a-workflow-that-fails-on-a-coverage-gap.md, Documentation/Planning/Decisions/README.md]
requirement: NFR-002
created: 2026-12-26
completed: 2026-12-26
---
# BL-3035 — Fail a workflow when a library drops below its coverage gates

## Goal

A gap in line coverage, branch coverage or CRAP score turns a workflow red without anyone running a script by hand.

## Context

NFR-002, NFR-003 and NFR-005 are `Draft`: `Measure-CodeQuality.ps1` exits 1 on a gap, but `gource.yml` ignores that exit code and nothing else runs it. `master` is protected: do not rename or change a job of `ci.yml`, and do not make the new job a required check, which is Stewart's decision.

## Acceptance criteria

- [x] `coverage-gate.yml` runs `Measure-CodeQuality.ps1` on Windows for a pull request to `master` and by hand, fails when the script does, and lists the gaps in its summary.
- [x] It splits the libraries over parallel jobs, every library measured exactly once (checked by the workflow itself), and the slowest job stays under 30 minutes.
- [x] One run on a branch is green or names real gaps; each real gap is filed as a task. The run is named in the Notes.
- [x] One run with a deliberate gap on a temporary branch that is never merged is red. The run is named in the Notes.
- [x] ADR-0233 records the decision, including that the job is not a required check.

## Notes

- Work is on branch `factory/bl-3035-work`: commit 7369e4685 is the change to land; the commit above it (65c9f09a2) is a temporary `push` trigger that never lands.
- Shard count 4: `gource.yml`'s unsharded coverage job took 14.7 to 17 minutes (jobs 160823171531, 160808389689), 11 of them building and testing.
- Run 52044065468 (branch, temporary trigger) is the green-or-real-gaps run. After it: file each gap, then push a second temporary commit with a deliberate gap for the red run.
- The published report of 2026-12-27T01:59Z names one gap: `CurrentUserIntermediateStore.Remove`, line 46 of `Foundation/Surl.Networking.UnitLibrary/UserIntermediateStores.cs`.

- Run 52044065468: shards 1 and 4 passed, 2 and 3 and the gate failed. 14.8, 10.6, 14.7 and 10.5 minutes for shards 2, 1, 3 and 4: the slowest is under half the 30 minute limit. No test failed; the skips were tests for other operating systems.
- Real gap, uncovered here too: `WebSocketHttp2Connection.RunSessionAsync` lines 161 to 163 (BL-3040).
- Runner-only gap, `Surl.Networking` measures 100% here: `CurrentUserIntermediateStore.Remove` line 46, the runner denies the store removal (BL-3041). ADR-0233 decision 7.

- Red run 52046799888 (branch commit e6f863b87, deliberate gap): the gate failed and named `Surl.Cookies` `TemporaryCoverageGap.PlantedUncoveredMember(int)`, lines 10 to 12, 0% line, with 107 of 107 libraries measured. It also named the Networking gap; the Ws one was covered in this run, so it depends on timing. Slowest shard: 16.2 minutes.
- Branch `factory/bl-3035-work` is left on GitHub with its two temporary commits; deleting it needs Stewart.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for run:52044065468 (Coverage gate)
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Done. coverage-gate.yml fails on a coverage gap and names the member; two real gaps filed (BL-3040, BL-3041)
