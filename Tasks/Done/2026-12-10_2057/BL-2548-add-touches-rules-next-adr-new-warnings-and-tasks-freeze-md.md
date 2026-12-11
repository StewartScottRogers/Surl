---
id: BL-2548
title: Add touches rules, next-adr, new warnings and Tasks/Freeze.md to the task board
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/skills/task-board/SKILL.md, .claude/skills/task-board/task-board.ps1, .claude/agents/task-planner.md, Tasks/Freeze.md]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2548 — Add touches rules, next-adr, new warnings and Tasks/Freeze.md to the task board

## Goal

The task board warns about hot touches, can name the next free ADR file, and can freeze paths for the refactor through `Tasks/Freeze.md`.

## Context

Plan A4 (section 3) and N3 (section 2.1). Evidence (section 1.2): 2,208 tasks since 2026-10-11, 89% of touch paths name a whole project; of 1,991 overlapping pairs, Composition library 27%, Composition tests 25%, Decisions folder named as a folder 18% (35 tasks, because the ADR number was unknown). `Test-Overlap` (task-board.ps1 lines 203-216) already supports file paths. Rules for SKILL.md and task-planner.md: doc and comment tasks name files; tasks changing named production files name their `<Class>Tests.cs`; never name `Documentation/Planning/Decisions` or `Conformance` as a folder. Script: `new` warns on whole hot projects (Surl.Composition.*, Surl.Cli.*, Surl.Conformance.UnitTests) and on the Decisions folder; `next-adr` returns the next ADR number not used by a file or any live task's touches; `Tasks/Freeze.md` lists frozen paths plus task IDs allowed through, and `next` and `capacity` skip any other task overlapping a frozen path (plan section 5). `Tasks/Freeze.md` starts with no frozen paths. Depends on nothing; runs beside A1 and A5.

## Acceptance criteria

- [x] SKILL.md and `.claude/agents/task-planner.md` state the three touches rules, and SKILL.md's command table lists `next-adr` and the freeze file.
- [x] `new` prints a warning for a hot whole project and for the Decisions folder, and still creates the task.
- [x] `next-adr` prints the next ADR number not used by a file or any live task's touches.
- [x] With a path frozen in `Tasks/Freeze.md`, `next` and `capacity` skip an overlapping task not named as allowed, and behave as before when no path is frozen.
- [x] All four behaviours are verified on a scratch board and the commands and outputs are recorded in Notes.

## Notes

Phase A, no freeze. Changes the board script, so keep the existing refusals unchanged.

Scratch board check (a temporary copy of Tasks, the skill folder and the Decisions folder under `%TEMP%\scratchboard`, run with Windows PowerShell 5.1: `powershell -NoProfile -ExecutionPolicy Bypass -File <copy>\task-board.ps1 <command>`):
- `next-adr` -> `ADR-0202` (files end at ADR-0201). After `new -Title "Scratch fine" -Touches "Application/Surl.Composition.UnitLibrary/Foo.cs,Documentation/Planning/Decisions/ADR-0300-x.md"` (no warning: files only), `next-adr` -> `ADR-0301`.
- `new -Touches "Application/Surl.Composition.UnitLibrary,Application/Surl.Cli.UnitTests,Conformance/Surl.Conformance.UnitTests,Documentation/Planning/Decisions,Conformance"` printed five WARNING lines (three whole hot projects, the Decisions folder, the Conformance folder) and still created BL-2565.
- Freeze: with the committed `Tasks/Freeze.md` (no items) `next` offered BL-2543 and `capacity` said `Capacity 5: 3 in Doing, 2 more can start (BL-2543, BL-2565).`. With `- Protocols/FileTransfer` under Frozen paths (BL-2543 touches it) `next` offered BL-2565 and `capacity` said `Capacity 4: ... 1 more can start (BL-2565).`; `status` showed `frozen by Protocols/FileTransfer`. With `- BL-2543` under Allowed tasks both were back to the unfrozen answers, and with Freeze.md deleted they were the same again.
- `status`, `next`, `capacity`, `next-id`, `move` and `archive` still work unchanged; `dedupe` still refuses without `-Since`.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Touches rules, next-adr, new warnings and Tasks/Freeze.md done and verified on a scratch board; build clean, 83 fast test projects passed.
