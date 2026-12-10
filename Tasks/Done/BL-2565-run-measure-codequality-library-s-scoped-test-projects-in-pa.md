---
id: BL-2565
title: Run Measure-CodeQuality -Library's scoped test projects in parallel
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Measure-CodeQuality.ps1]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2565 — Run Measure-CodeQuality -Library's scoped test projects in parallel

## Goal

`Measure-CodeQuality.ps1 -Library <name>` finishes faster than a whole-solution run on a warm build, with the same figures.

## Context

BL-2547 scoped `-Library` to the library's reverse closure (via `Get-AffectedProjects.ps1 -Project`), but it runs the
scoped `*.UnitTests` projects one at a time. Its own comparison (task Log of BL-2547) found the scoped runs for
Surl.Cli.UnitLibrary (7 projects, 4.26 min) and Surl.Core.UnitLibrary (17 projects, 4.24 min) slower in wall time than
the full solution run (2.57 min), because the solution run tests projects in parallel. Plan:
Documentation/Planning/Project-Split-Plan.md, section 2.1 and item A3. One way: write a temporary solution filter
(`.slnf`) naming the scoped test projects in the scratch/temp folder and run `dotnet test` on it once with the same
coverage arguments, so MSBuild runs them in parallel; keep the no-`-Library` path unchanged.

## Acceptance criteria

- [x] With `-Library`, the scoped test projects run in one parallel `dotnet test` invocation (or an equivalent parallel run), and any temporary file is removed afterwards.
- [x] For Surl.Cli.UnitLibrary and Surl.Core.UnitLibrary, line, branch, member count, failing members and worst CRAP equal a full run's, recorded in the Log.
- [x] On a warm build, each scoped run's wall time is lower than the full run's, with all three times recorded in the Log.
- [x] The script's header help describes the scoped run as it now works.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Implemented. With -Library the scoped *.UnitTests projects run in one `dotnet test` of a temporary ScopedTests.slnf (written to ResultsDirectory, removed in a finally block; verified gone). Header help updated. No-`-Library` path unchanged (single `dotnet test Surl.slnx`).
- 2026-12-10: Measured, warm build, same worktree, one run at a time, other lanes active. Full run 3.7 min (84 assemblies, 0 failing); Surl.Cli.UnitLibrary scoped (7 test projects) 2.0 min; Surl.Core.UnitLibrary scoped (17 test projects) 2.0 min. Figures equal a full run's: Cli line 5539/5539, branch 1753/1753, 748 members, 0 failing, worst CRAP 10; Core line 1491/1491, branch 453/453, 322 members, 0 failing, worst CRAP 6. BL-2547 had 4.26 and 4.24 min scoped.
- 2026-12-10: Doing -> Done. Measure-CodeQuality -Library runs its scoped test projects in one parallel dotnet test; Cli and Core figures equal a full run and wall time is lower
- 2026-12-10: Integrated on the unmoved path (short lock, ADR-0202): started 19:17:30Z, lock acquired 19:28:58Z, released 19:29:40Z (42 s); affected-set check not needed (origin/factory/phase-1 had not moved since the whole-solution build and 83 fast test projects, all passed).
