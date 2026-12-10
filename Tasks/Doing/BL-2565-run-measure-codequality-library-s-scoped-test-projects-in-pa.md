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
completed:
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

- [ ] With `-Library`, the scoped test projects run in one parallel `dotnet test` invocation (or an equivalent parallel run), and any temporary file is removed afterwards.
- [ ] For Surl.Cli.UnitLibrary and Surl.Core.UnitLibrary, line, branch, member count, failing members and worst CRAP equal a full run's, recorded in the Log.
- [ ] On a warm build, each scoped run's wall time is lower than the full run's, with all three times recorded in the Log.
- [ ] The script's header help describes the scoped run as it now works.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
