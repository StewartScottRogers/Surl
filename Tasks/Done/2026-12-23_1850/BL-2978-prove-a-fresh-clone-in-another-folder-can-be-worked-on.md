---
id: BL-2978
title: Prove a fresh clone in another folder can be worked on
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2975, BL-2976, BL-2977]
touches: [Test-ReadyToRetire.ps1, Documentation/Wiki/Running-The-Repository.md, Documentation/Wiki/New-Computer.md, Documentation/Planning/Decisions/ADR-0231-the-repository-holds-everything-needed-to-work-on-surl.md]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2978 — Prove a fresh clone in another folder can be worked on

## Goal

A new clone from GitHub, in a folder with a different name and a space in its path, builds, passes the fast tests and runs the board scripts with nothing taken from the old checkout.

## Context

ADR-0231 decision 1 is intent until this is shown. Clone from GitHub, not from the local checkout, and delete only that clone afterwards. A second computer is a better proof, but it is Stewart's to supply; say in the Notes what a clone on the same computer cannot show, such as tools already installed.

## Acceptance criteria

- [x] Notes give the clone's commit, the build result, the fast test totals, and the output of `Test-ComputerSetup.ps1`, `integrate-queue.ps1 selftest` and `task-board.ps1 status` in that clone.
- [x] Every fault found is fixed or filed.
- [x] ADR-0231 says decision 1 is proved, with the date and what was not covered.

## Notes

Clone of `factory/phase-1` at f34e21f76 from GitHub, in a new temporary folder `surl fresh computer\Surl clone`, with `NUGET_PACKAGES` set to an empty folder.

- `Test-ComputerSetup.ps1`: exit 0, nothing required missing, 1 optional line missing (the Visual Studio Installer folder on `PATH`).
- `integrate-queue.ps1`: `paths` named the clone's own `Surl clone.lanes`; `selftest` ended `SELFTEST PASSED`. `task-board.ps1 status` listed the board. `Test-ReadyToRetire.ps1` found only the task in `Doing`.
- `dotnet build Surl.slnx -warnaserror`: 0 warnings, 0 errors, 64 s.
- Fast tests: 106 projects, 40,444 passed, 0 failed, 12 skipped. The clone's working tree was clean afterwards.

A clone on the same computer cannot show that the tools install from nothing, that the sign-ins work, or that anything outside the checkout is not needed: git, the SDK, gh and the pinned curl builds were already there.

Two faults were found by running `Test-ReadyToRetire.ps1` on the real main checkout (11 s; refs, stashes, worktrees and status identical before and after) and fixed here. A Done task whose title names another task was filed under the lower id, so 9 stashes of finished tasks, two of them written `bl2419` and `bl2406`, were listed as unfinished. And 1,274 ignored `TestResults` folders hid the 22 ignored paths that matter.

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. A fresh clone in another folder builds, passes the fast tests and runs the board scripts
