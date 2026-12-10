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
completed:
---
# BL-2545 — Add Get-AffectedProjects.ps1 reverse-closure script

## Goal

`Get-AffectedProjects.ps1` at the repository root prints the reverse ProjectReference closure of the paths changed between two git refs, so a lane can test only the affected test projects.

## Context

Plan A1 in `Documentation/Planning/Project-Split-Plan.md` (section 3; recommendation N1 in section 2.1). Evidence (section 1.1): the integrate lock caps landings at about 13-15 an hour because it runs the whole fast suite; section 1.5: a Cli edit rebuilds and retests Composition, Api, Mcp, Control, Console and their tests. Solution-wide files forcing the full suite: Directory.Build.props, Directory.Packages.props, global.json, Surl.slnx, MSTestSettings.cs, CodeMetricsConfig.txt, .editorconfig, `*.props`, `*.targets`, and any change to Surl.Protocol.Abstractions. PowerShell only: no Python, and Pester is not available on Linux CI. Depends on nothing; runs beside A4 (BL-2548) and A5 (BL-2549). A2 (BL-2546) and A3 (BL-2547) use its output.

## Acceptance criteria

- [ ] `Get-AffectedProjects.ps1 -From <ref> -To <ref>` prints the changed projects plus every project that references them transitively (reads ProjectReference items from the csproj files), one path per line, and says when the full suite is required.
- [ ] A change in Surl.Protocol.Abstractions, or in any solution-wide file listed in Context, yields every project.
- [ ] A help-only change in Surl.Cli yields Cli, Composition, Api, Mcp, Console, Control and their tests.
- [ ] Verified by running it over 5 recorded git ranges, whose refs and outputs are written in Notes.
- [ ] The script is plain PowerShell with no module or Python dependency and runs under `powershell -NoProfile`.

## Notes

Phase A has no freeze. Never edit anything but the script.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
