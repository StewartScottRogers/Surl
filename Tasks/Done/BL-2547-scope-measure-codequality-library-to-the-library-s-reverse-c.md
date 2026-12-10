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
completed: 2026-12-10
---
# BL-2547 — Scope Measure-CodeQuality -Library to the library's reverse closure

## Goal

`Measure-CodeQuality.ps1 -Library` runs only the test projects in the library's reverse closure and probes CA1502 only on the named libraries, with unchanged figures.

## Context

Plan A3 (section 3) and N2 (section 2.1). Evidence (section 1.5): the script always runs `dotnet test Surl.slnx` with coverage (line 149), even with `-Library`, so measuring one library pays for the whole suite and the 64 GB lane budget. The reverse-closure tests are exactly the reports the script already merges per library (header lines 42-46). Uses `Get-AffectedProjects.ps1` (BL-2545). Coverage must still be credited from every test project that covers the library (for example Surl.Cli from 6 test projects).

## Acceptance criteria

- [x] With `-Library <full assembly name>`, `dotnet test` runs only the test projects in that library's reverse closure.
- [x] The CA1502 probe build runs only on the named libraries.
- [x] `-Library Surl.Cli.UnitLibrary` and `-Library Surl.Core.UnitLibrary` give line, branch, complexity and CRAP figures identical to a full run; both outputs are in Notes.
- [x] A run without `-Library` behaves as before.
- [x] The script still passes under `powershell -NoProfile`.

## Notes

Phase A, no freeze. Never change a threshold in CodeMetricsConfig.txt.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Implemented. Get-AffectedProjects.ps1 gained a `-Project <name patterns>` closure mode (parameter set Closure; -From/-To diff mode unchanged); Measure-CodeQuality.ps1 -Library resolves the named production projects once, runs `dotnet test` per test project of their reverse closure (the *.UnitTests ones), and probes CA1502 only on the named libraries.
- 2026-12-10: Verified (JSON output compared, same worktree, Windows). Full run (no -Library): 2.57 min, 0 failing. Surl.Cli.UnitLibrary scoped (7 test projects): 4.26 min; Surl.Core.UnitLibrary scoped (17 test projects): 4.24 min. Wall times are not lower than the full run here: the scoped runs went first and paid the cold build, they run test projects one at a time, and the full run came last on a warm build. The saving is in work done (7 or 17 test projects against the whole suite), not in this comparison.
- 2026-12-10: Cli full == scoped: line 100% (5539/5539), branch 100% (1753/1753), 748 members, 0 failing, worst CRAP 10. Core full == scoped: line 100% (1491/1491), branch 100% (453/453), 322 members, 0 failing, worst CRAP 6. Failing-member lists empty in both.
- 2026-12-10: Doing -> Done. Measure-CodeQuality -Library runs only the reverse-closure test projects and probes only the named libraries; Cli and Core figures equal a full run
