---
id: BL-2547
title: Scope Measure-CodeQuality -Library to the library's reverse closure
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2545]
touches: [Measure-CodeQuality.ps1]
requirement: none
created: 2026-12-10
completed:
---
# BL-2547 — Scope Measure-CodeQuality -Library to the library's reverse closure

## Goal

`Measure-CodeQuality.ps1 -Library` runs only the test projects in the library's reverse closure and probes CA1502 only on the named libraries, with unchanged figures.

## Context

Plan A3 (section 3) and N2 (section 2.1). Evidence (section 1.5): the script always runs `dotnet test Surl.slnx` with coverage (line 149), even with `-Library`, so measuring one library pays for the whole suite and the 64 GB lane budget. The reverse-closure tests are exactly the reports the script already merges per library (header lines 42-46). Uses `Get-AffectedProjects.ps1` (BL-2545). Coverage must still be credited from every test project that covers the library (for example Surl.Cli from 6 test projects).

## Acceptance criteria

- [ ] With `-Library <full assembly name>`, `dotnet test` runs only the test projects in that library's reverse closure.
- [ ] The CA1502 probe build runs only on the named libraries.
- [ ] `-Library Surl.Cli.UnitLibrary` and `-Library Surl.Core.UnitLibrary` give line, branch, complexity and CRAP figures identical to a full run; both outputs are in Notes.
- [ ] A run without `-Library` behaves as before.
- [ ] The script still passes under `powershell -NoProfile`.

## Notes

Phase A, no freeze. Never change a threshold in CodeMetricsConfig.txt.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
