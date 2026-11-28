---
id: BL-2161
title: Keep task-board dedupe from breaking a task ID range when it renumbers one end
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/skills/task-board/task-board.ps1, .claude/skills/task-board/SKILL.md]
requirement: none
created: 2026-11-28
completed:
---
# BL-2161 — Keep task-board dedupe from breaking a task ID range when it renumbers one end

## Goal

After `task-board.ps1 dedupe` renumbers a task, no `BL-<a> to BL-<b>` range it rewrote is left backwards or naming
tasks it did not mean without the run saying so.

## Context

Noticed while working BL-2136 on 2026-11-28. `dedupe` rewrites the old ID wherever the Markdown changed since the ref
mentions it, an end of a range included: commit `84e941e67` turned `BL-1040` into `BL-1045` in the decisions index,
leaving `BL-1045 to BL-1044`. BL-2160 corrects the documents already affected.

Decide in the task whether the script rewrites such a range into a list of IDs or only warns, naming file and line.

## Acceptance criteria

- [ ] A `dedupe` run on a copy of a board whose renumbered ID is one end of a range in a changed Markdown file leaves
  the file naming the right tasks, or writes a warning naming that file and line; the commands used are under Notes.
- [ ] The `dedupe` row of `SKILL.md` says what the script does with a range.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
