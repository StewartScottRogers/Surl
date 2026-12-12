---
id: BL-2852
title: Quote paths with spaces in Measure-CodeQuality.ps1 and prove it with a scripted check
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Measure-CodeQuality.ps1, Test-MeasureCodeQualityWithSpacedPaths.ps1]
requirement: none
created: 2026-12-11
completed:
---
# BL-2852 — Quote paths with spaces in Measure-CodeQuality.ps1 and prove it with a scripted check

## Goal

`Measure-CodeQuality.ps1` measures a library and writes its report when every path it uses (the checkout, `-ResultsDirectory`, `-ReportPath`, `-JsonPath`, `$env:TEMP`) contains a space, and creates nothing in the checkout outside the paths it was given.

## Context

- Seen in BL-2835's lane on 2026-12-11: under the user profile `C:\Users\Stewart Rogers`, a `Measure-CodeQuality.ps1` run broke on the report path and left a stray folder named `Rogers` in the lane's worktree. A path split at its space and the second half was used as a relative path. The folder is gone now, so the exact command is unknown: reproduce first.
- Where paths reach other programs in `Measure-CodeQuality.ps1` (read these first):
  - the default results directory, `Get-CheckoutResultsDirectory`, under `$env:TEMP\SurlCodeQuality` (about line 130);
  - `dotnet test` with `--results-directory $ResultsDirectory` and `--collect:Code Coverage;Format=cobertura` (about lines 185-217), and the temporary `ScopedTests.slnf`;
  - the CA1502 probe build: `dotnet build $project.FullName "-p:CodeMetricsConfigFile=$probeConfig"` (about line 256). An MSBuild property whose value holds a space is a likely suspect;
  - `Get-AffectedProjects.ps1 -Project`, called with `&` for `-Library` (about line 177);
  - `Out-File -FilePath $ReportPath` and `$JsonPath` (end of the script).
- Something else to check: the main checkout's root holds untracked folders `Surl.Composition.UnitLibrary\<guid>\` and `Surl.Composition.Stores.UnitLibrary\<guid>\`. Each holds a coverage file named `Stewart Rogers_STEWART-ROGERS-_2026-12-10.16_59_09.cobertura.xml`, and the user name in it has a space. Find out whether the same defect made them, and record the answer in `## Notes`. Do not delete them; that is the coordinator's call.
- How the script is called matters too. A caller in Git Bash or `cmd` that leaves a path unquoted splits it before PowerShell sees it. Check that the examples in the script's comment-based help (`.EXAMPLE`) and in `.claude/commands/task-run.md` quote paths. If `task-run.md` needs a change, it is a separate task, because this task's `touches` does not name it.
- PowerShell only (root `CLAUDE.md`: no Python). Change `Get-AffectedProjects.ps1` only if the reproduction shows it at fault. If so, add it to this task's `touches` before you edit it.

## Acceptance criteria

- [ ] `## Notes` gives the command that reproduced the failure before the fix and names the line that split the path.
- [ ] A new `Test-MeasureCodeQualityWithSpacedPaths.ps1` at the repository root runs `Measure-CodeQuality.ps1 -Library Surl.Cryptography.Poly1305.UnitLibrary` (or another small library), with `-ResultsDirectory`, `-ReportPath` and `-JsonPath` all under a new temporary folder whose name contains a space. It exits 0 only when the report and the JSON exist there and the checkout gained no untracked top-level entry (`git status --porcelain --untracked-files=all`, compared before and after).
- [ ] That check exits non-zero against the unfixed script (stated in `## Notes`) and exits 0 after the fix.
- [ ] `powershell -NoProfile -File Measure-CodeQuality.ps1 -Library Surl.Cryptography.Poly1305.UnitLibrary` still gives the same report as before the fix, from a path without a space.
- [ ] Every path the script passes to `dotnet` or to another script is passed as one argument, and a comment at each place says so where the quoting is not obvious.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
