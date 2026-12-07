---
id: BL-2407
title: Say the dark factory shifts are retired in README and the wiki
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [README.md, Documentation/Wiki/Home.md, Documentation/Wiki/Dark-Factory-Recipes.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2407 — Say the dark factory shifts are retired in README and the wiki

## Goal

A reader of README.md and the wiki is not told to run `RunDarkFactory.cmd`; they are told how the board is worked now.

## Context

Root `CLAUDE.md` (commit 1a84db79f, 2026-12-03, section "Dark factory") says do not start `RunDarkFactory.cmd` shifts or herdr tabs; the session coordinates worktree subagents, and the script and recipes page "stay in the repository but are not used". Still stated as current practice:
- `README.md:624-633` ("Run. `RunDarkFactory.cmd` takes the next ready task ...") and `README.md:695-702` ("Run a factory shift (Windows) ... `RunDarkFactory.cmd -NewTab -Lanes Auto -Continuous`").
- `Documentation/Wiki/Home.md` row for Dark-Factory-Recipes: "Running the dark factory almost unattended: start, watch, feed, restart".
- `Documentation/Wiki/Dark-Factory-Recipes.md:1-6` opens as a how-to with no note that it is not used.

## Acceptance criteria

- [x] `README.md` no longer says `RunDarkFactory.cmd` takes the next task; it says Claude Code subagents work the board, one worktree subagent per task, as root `CLAUDE.md` "Dark factory" states, and points there rather than repeating the limits.
- [x] `README.md` no longer gives `RunDarkFactory.cmd -NewTab -Lanes Auto -Continuous` as the way to run work.
- [x] `Dark-Factory-Recipes.md` opens with one sentence saying it describes the retired shift script and is not used since 2026-12-03; `Home.md`'s row says the same.

## Notes

Documentation only.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. README, wiki Home and Dark-Factory-Recipes say the shift script is retired and subagents work the board
