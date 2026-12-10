---
id: BL-2545
title: Add Get-AffectedProjects.ps1 reverse-closure script
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Get-AffectedProjects.ps1]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2545 — Add Get-AffectedProjects.ps1 reverse-closure script

## Goal

`Get-AffectedProjects.ps1` at the repository root prints the reverse ProjectReference closure of the paths changed between two git refs, so a lane can test only the affected test projects.

## Context

Plan A1 in `Documentation/Planning/Project-Split-Plan.md` (section 3; recommendation N1 in section 2.1). Evidence (section 1.1): the integrate lock caps landings at about 13-15 an hour because it runs the whole fast suite; section 1.5: a Cli edit rebuilds and retests Composition, Api, Mcp, Control, Console and their tests. Solution-wide files forcing the full suite: Directory.Build.props, Directory.Packages.props, global.json, Surl.slnx, MSTestSettings.cs, CodeMetricsConfig.txt, .editorconfig, `*.props`, `*.targets`, and any change to Surl.Protocol.Abstractions. PowerShell only: no Python, and Pester is not available on Linux CI. Depends on nothing; runs beside A4 (BL-2548) and A5 (BL-2549). A2 (BL-2546) and A3 (BL-2547) use its output.

## Acceptance criteria

- [x] `Get-AffectedProjects.ps1 -From <ref> -To <ref>` prints the changed projects plus every project that references them transitively (reads ProjectReference items from the csproj files), one path per line, and says when the full suite is required.
- [x] A change in Surl.Protocol.Abstractions, or in any solution-wide file listed in Context, yields every project.
- [x] A help-only change in Surl.Cli yields Cli, Composition, Api, Mcp, Console, Control and their tests.
- [x] Verified by running it over 5 recorded git ranges, whose refs and outputs are written in Notes.
- [x] The script is plain PowerShell with no module or Python dependency and runs under `powershell -NoProfile`.

## Notes

Phase A has no freeze. Never edit anything but the script.

Usage: `powershell -NoProfile -File Get-AffectedProjects.ps1 -From <ref> [-To <ref>]` (`-To` defaults to HEAD). Standard output is one repository-relative csproj path per line; status lines start with `# ` and say whether the full suite is required and why. Callers keep lines that do not start with `# `. Closure is read from the csproj files in the working tree, so check `-To` out first. Files outside any project folder (Tasks, Documentation, root scripts) affect no project. Run under Windows PowerShell 5.1 (the `powershell` runs below) and pwsh 7.6.

Verified ranges (real commits of factory/phase-1; the sixth is the solution-wide case):

1. `010e21eec~1..010e21eec`, help-only change in Surl.Cli (AiHelp*, ManualText and their tests): `# Full suite not required: 2 changed project(s), 13 affected of 167.` Output: Surl.Api, Surl.Api.UnitTests, Surl.Cli.UnitLibrary, Surl.Cli.UnitTests, Surl.Composition.UnitLibrary, Surl.Composition.UnitTests, Surl.Console, Surl.Console.UnitTests, Surl.Control.UnitTests, Surl.Mcp, Surl.Mcp.UnitLibrary, Surl.Mcp.UnitTests, Surl.Conformance.UnitTests. Surl.Control.UnitLibrary is not in it because it does not reference Cli; only its tests do.
2. `095669811~1..095669811`, Surl.Protocol.Abstractions change: `# FULL SUITE REQUIRED: Surl.Protocol.Abstractions changed: Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChangedEvent.cs`, all 167 projects printed.
3. `3ed492030~1..3ed492030`, Http routes feature: 8 changed, 15 affected (Api, Cli, Composition, Console, Control tests, Mcp, Conformance tests, Http and their tests).
4. `229281648~1..229281648`, Composition/Mcp session publish: 7 changed, 28 affected, full suite not required.
5. `6c87d3146~1..d9608fe9b`, documents and tasks only: 0 changed, 0 affected, empty output.
6. `9082fa787~1..9082fa787`, Directory.Packages.props: `# FULL SUITE REQUIRED: solution-wide file changed: Directory.Packages.props`, all projects printed.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Get-AffectedProjects.ps1 prints the reverse ProjectReference closure of a git range and says when the full suite is required
