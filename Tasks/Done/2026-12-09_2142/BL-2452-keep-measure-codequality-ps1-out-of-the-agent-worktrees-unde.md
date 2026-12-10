---
id: BL-2452
title: Keep Measure-CodeQuality.ps1 out of the agent worktrees under .claude/worktrees
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Measure-CodeQuality.ps1]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2452 — Keep Measure-CodeQuality.ps1 out of the agent worktrees under .claude/worktrees

## Goal

`Measure-CodeQuality.ps1` reads only the checkout it runs in: its exclusions section and its `-Library` probe build
never include files from the agent worktrees under `.claude\worktrees\`, even when such worktrees exist.

## Context

The coverage audit of 17d97f4ca (2026-12-07) ran in `Z:\repos\Surl`, which holds gitignored agent worktrees
(`.claude/worktrees/agent-a4d8607a7e10cd351`, `agent-afc465c01778afa6c`, `agent-ab8228d4c5bb831bb`, listed by
`git worktree list`; `.gitignore` line 375). The report's "Coverage exclusions in production code" section listed
126 entries, but the checkout's own production code has 42. Each worktree that holds a full checkout added another
copy of all 42, under `.claude\worktrees\agent-...\`.

Two places recurse from `$repositoryRoot` and filter out only `bin`, `obj` and `data`:

- `Measure-CodeQuality.ps1:495`, the `$excludeHits` scan (`Get-ChildItem -Path $repositoryRoot -Filter '*.cs' -Recurse`).
- `Measure-CodeQuality.ps1:183`, the `-Library` probe-project list (`Get-ChildItem -Path $repositoryRoot -Filter
  '*.csproj' -Recurse`). With a worktree present, this matches each library's copy in the worktree as well, and
  probe-builds it.

## Acceptance criteria

- [x] Both file lists take only files tracked in this checkout (for example through `git ls-files`) or skip
      `.claude\worktrees\`. Whichever is chosen, the comment above each list says why.
- [x] With at least one agent worktree present under `.claude\worktrees\`, `Measure-CodeQuality.ps1 -SkipTestRun`
      lists no path starting with `.claude\` in its exclusions section, and lists the same exclusions as
      `git grep -n "ExcludeFromCodeCoverage" -- "*.cs" ":!*UnitTests*"` (42 at 17d97f4ca).
- [x] `Measure-CodeQuality.ps1 -Library Surl.Cookies.UnitLibrary -SkipTestRun`, with no probe log in the results
      directory, builds `Foundation\Surl.Cookies.UnitLibrary\Surl.Cookies.UnitLibrary.csproj` once and no copy of it
      under `.claude\worktrees\` (its "Measuring complexity of ..." line appears once).
- [x] The script's `-?` help, or its comment-based help, still describes the behaviour accurately.

## Notes

- Filed by the coverage audit. Measurement only; no threshold changes.
- Also seen in the same audit, and not part of this task: the probe build fails with MSB3027 when a `surl.exe`
  started from `Application\Surl.Console\bin\Debug\net10.0` is still running, because it cannot copy over the locked
  DLLs. The audit worked around it by doing the probe build in a detached worktree at the same commit and mapping
  the paths back.

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. Measure-CodeQuality.ps1 skips .claude/worktrees in the exclusions scan and the -Library probe list
