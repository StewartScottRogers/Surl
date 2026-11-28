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
completed: 2026-11-28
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

- [x] A `dedupe` run on a copy of a board whose renumbered ID is one end of a range in a changed Markdown file leaves
  the file naming the right tasks, or writes a warning naming that file and line; the commands used are under Notes.
- [x] The `dedupe` row of `SKILL.md` says what the script does with a range.

## Notes

- Decided (Claude): warn, do not rewrite the range into a list. The script cannot know which tasks a range meant (a
  list would be a guess, and a long range a long guess); a warning naming file and line is the simpler, safe answer.
  The renamed end is still rewritten, as every other mention is.
- Each warning is one `WARNING:` line holding `<old> -> <new>`, so `RunDarkFactory.ps1`, which keeps only the `dedupe`
  lines matching `->`, puts it in its renumbering commit message and trace without a change to that script.
- Ranges recognised: `to`, `through`, `thru` (may wrap a line or a block quote), `..`, `...`, an ellipsis, a hyphen or
  another dash; IDs bare, in backticks, bold or a Markdown link. A comma list and two list items do not warn. A range
  whose last end omits `BL-` (`BL-001 to 004`) is not recognised; none was found in the repository's Markdown.
- The script stays ASCII only: the ellipsis is `[char]0x2026` and dashes are `\p{Pd}`.
- Check run: a throwaway PowerShell script in `%TEMP%\bl2161-test` (not committed) built a scratch board (git
  repository; `BL-001` and `BL-002` committed; then a second `BL-001` task and a changed `Documentation\Index.md`),
  set `CLAUDE_PROJECT_DIR` to the copy and ran, in it:
  `powershell -NoProfile -ExecutionPolicy Bypass -File <copy>\.claude\skills\task-board\task-board.ps1 dedupe -Since HEAD`.
  It printed `BL-001 -> BL-003  new`, then ten warnings: line 7 of the renumbered task's file and lines 1, 2, 3, 5,
  6, 7, 13, 14 and 15 of `Documentation/Index.md`, e.g.
  `WARNING: BL-001 -> BL-003 changed an end of a task ID range at Documentation/Index.md:1, which now reads 'BL-003 to BL-002'. Check that it names the tasks it meant.`
  No warning for the comma list, the two list items, the range with neither end renamed or the "Renumbered from" line.
- Verify: `dotnet build --no-restore -warnaserror` 0 warnings; `dotnet format --verify-no-changes` clean; fast tests
  31043 passed, 0 failed, 3 skipped.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. dedupe now warns, naming file and line, for each task ID range whose end it renumbers; SKILL.md says so.
