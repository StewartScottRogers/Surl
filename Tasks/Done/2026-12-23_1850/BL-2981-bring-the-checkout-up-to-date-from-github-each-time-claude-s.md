---
id: BL-2981
title: Bring the checkout up to date from GitHub each time Claude starts
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/hooks/update-checkout.ps1, .claude/settings.json, RunClaude.cmd, hrdrClaudeNative.cmd, CLAUDE.md, Documentation/Wiki/New-Computer.md]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2981 — Bring the checkout up to date from GitHub each time Claude starts

## Goal

Claude starts from the newest commits on GitHub, on any computer, without losing work that is only there.

## Context

Stewart, 2026-12-23: whenever Claude starts, pull the changes made since the last start. Work moves between computers (ADR-0231). `RunClaude.cmd` may replace itself while cmd reads it, so it updates in one block and then starts itself again.

## Acceptance criteria

- [x] `RunClaude.cmd` and a SessionStart hook both run the update.
- [x] It only fast-forwards; unsaved, untracked and unpushed work is kept, and the reason for not updating is printed.
- [x] Being offline does not stop Claude from starting.

## Notes

Tried in throwaway repositories with a stand-in `claude`, in paths with spaces: nothing new, a pull that replaces `RunClaude.cmd` while it runs, a changed file in the way, an untracked file, an unpushed commit, commits on both sides, another branch, a wrong `GIT_DIR`, no branch, and offline. 2.4 s on the real checkout. The hook documentation does not say whether `CLAUDE.md` is read before or after a SessionStart hook, so the script says when it changed.

Stewart then asked for `hrdrClaudeNative.cmd` too: it left the checkout it sits in alone, and now updates it first in the same way. Its configuration and step 6 were run in throwaway repositories: nothing new, a pull that replaces the running file, an unsaved change in the way, no clone yet, an existing clone, and another repository. Its install, herdr and launch steps were not run.

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. RunClaude.cmd and a SessionStart hook fast-forward the checkout
