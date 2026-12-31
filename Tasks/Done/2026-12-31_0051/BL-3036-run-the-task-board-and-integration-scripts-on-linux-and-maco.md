---
id: BL-3036
title: Run the task board and integration scripts on Linux and macOS
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/skills/task-board, Test-ComputerSetup.ps1, Test-AffectedProjects.ps1, Get-AffectedProjects.ps1, Documentation/Wiki/New-Computer.md, .github/workflows/board-scripts.yml]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3036 — Run the task board and integration scripts on Linux and macOS

## Goal

The task board and integration scripts, and `Test-ComputerSetup.ps1`, run on Linux and macOS as they do on Windows,
and a workflow shows it.

## Context

`Documentation/Wiki/New-Computer.md` said these scripts had not been tried on Linux or macOS. Until BL-3036 was claimed,
this file held a copy of BL-3037's Goal, Context and criteria by mistake; the lane replaced them from the task's title,
`touches` and brief.

## Acceptance criteria

- [x] `board-scripts.yml` runs the board and integration scripts and `Test-ComputerSetup.ps1` on Linux, macOS and Windows (PowerShell 7 and Windows PowerShell 5.1), and a run is green. The run is named in the Notes.
- [x] What they print and exit with in Windows PowerShell 5.1 is unchanged.
- [x] `New-Computer.md` says what runs on Linux and macOS and what still does not.

## Notes

- Found by reading, fixed for Linux and macOS: `publish-board.ps1` piped `mktree` through `cmd`; `Test-AffectedProjects.ps1` started `powershell`; printed task paths used backslashes; `dispatch-workflow.ps1` built one path with a backslash; the `integrate-queue.ps1` selftest expected a backslash and a case-insensitive file system.
- `Test-BoardScripts.ps1` copies the scripts into a temporary checkout, worktree and bare origin, and stops unless the queue and lock are inside it. Passed on this Windows computer in 5.1 and 7.6.6 on 2026-12-26.
- Temporary branch `factory/bl-3036-work` holds the work and a push trigger commit that never lands.
- Run https://github.com/StewartScottRogers/Surl/actions/runs/52043811825 (2026-12-27 UTC): green on macOS, Ubuntu and Windows (PowerShell 7.6.11 and Windows PowerShell 5.1) at the first attempt; on each, Test-ComputerSetup.ps1 exited 0 and Test-AffectedProjects.ps1 ran Surl.Cookies.UnitTests (31 passed).
- Not proved: a real dispatch by dispatch-workflow.ps1 (dry run only), the board-scripts pull_request and workflow_dispatch triggers (the run used the temporary push trigger), and the full-suite path of Test-AffectedProjects.ps1 off Windows.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. The board and integration scripts run on Linux, macOS and Windows (run 52043811825), and board-scripts.yml checks them.
