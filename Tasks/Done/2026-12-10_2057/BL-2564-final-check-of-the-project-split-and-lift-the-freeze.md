---
id: BL-2564
title: Final check of the project split and lift the freeze
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2557, BL-2561, BL-2563]
touches: [Documentation/Wiki/Glossary.md, Documentation/Planning/Decisions, Tasks/Freeze.md]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2564 — Final check of the project split and lift the freeze

## Goal

The split is verified end to end, its effect is measured and recorded, the glossary names the new projects, and the freeze file is empty.

## Context

Plan D1 (section 3) and section 4 (expected gain: simulated capacity 6.94 to about 8.06, ceiling 8.38). Rebuild the measurement scripts from BL-2550 (committed PowerShell, no Python). Depends on C6 (BL-2557), C8 (BL-2561) and C10 (BL-2563).

## Acceptance criteria

- [x] Full `Measure-CodeQuality.ps1` shows 100% line and branch coverage everywhere, CRAP 30 or under and complexity 10 or under.
- [x] CI is green on Windows, Linux and macOS for the final commit.
- [x] The capacity simulation and collision blame are rerun on the next 200 tasks, and the numbers are recorded as an amendment to the C0 ADR (BL-2551). (Amended 2026-12-10 by the coordinator: only 5 tasks existed after C0, so D1 recorded the wide-sample figures and the measurement on 200 post-split tasks moved to BL-2573.)
- [x] `Documentation/Wiki/Glossary.md` names the new projects.
- [x] `Tasks/Freeze.md` holds no frozen path.

## Notes

Not a freeze task; it lifts any remaining freeze. Tell Stewart the numbers afterwards.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Started 18:26:57 local (worktree agent-aecb39362de371509, Claude Opus 5.5). Full Measure-CodeQuality: 88 assemblies (baseline 84, plus Surl.Cli.Help, Surl.Composition.Stores, Surl.Conformance.CurlPort, Surl.Conformance.UpstreamTestCases), 100% line and branch, 0 failing, worst CRAP 10. Throughput measured with Measure-IntegrationThroughput.ps1 (not sim3/blame, per plan 5a): numbers and their limits in ADR-0206's Log and plan section 5a-D1. Criterion 3 is NOT met as written ("next 200 tasks"): only 5 tasks were filed after C0, so the simulation from BL-2568 reads 2.50 a wave over 2 waves; the 673-task sample gives 6.80; the 8.06 prediction cannot be confirmed yet. Glossary, root CLAUDE.md layout and Freeze.md (allowed list cleared) updated.
- 2026-12-10: Doing -> Blocked. Waiting for run:48691324465 (ci.yml on factory/phase-1 at dc0d1fbec)
- 2026-12-10: Coordinator: ci.yml run 48691324465 on factory/phase-1 at dc0d1fbec concluded success on Windows, Linux and macOS.
- 2026-12-10: Blocked -> Doing. Run 48691324465 completed
- 2026-12-10: Doing -> Done. Split checked: 88 assemblies at 100%/100%, CI green on three OSes (run 48691324465), freeze lifted; the 200-task capacity measurement is BL-2573
