---
name: gap-office
description: How to run a gap analysis of Surl against upstream curl with the gap office, step by step - measure, analyse, write GF findings, file tasks. Use when Stewart asks for a gap analysis, before a release, when a pinned build or a pass-rate row changes, or when handling a gap finding. The interactive or coordinating session only; a lane or subagent never runs it.
---
# Run the gap office

The gap office measures what Surl does not yet do against upstream curl
([ADR-0243](../../../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md), section 4;
[Gap/README.md](../../../Gap/README.md) says what is and is not measured). The only oracle is the pinned upstream
curl of `UpstreamCurlBuilds.json`, never the Curl port
([ADR-0003](../../../Documentation/Planning/Decisions/ADR-0003-upstream-curl-is-surls-only-oracle.md)).

**Only the session Stewart talks to runs this.** A lane or any other subagent never runs a gap analysis or any step
below. (A lane may still change `Gap/` when its task's `touches` names it.)

## When an analysis is due

- when Stewart asks;
- before a release;
- when a pinned build or a pass-rate row changes.

Nothing schedules one, and it blocks neither a merge nor a release.

## Rules for the whole run

- Commands are PowerShell, run from the main checkout's root. Variables do not survive between tool calls: print the
  values of step 1 and set them again in each call that uses them.
- Claude files the tasks without asking. **Only Stewart sets a finding to `rejected`**, with a reason.
- Analysts count against the limits in root `CLAUDE.md`: at most 9 subagents and 64 GB of RAM.
- Never delete with a wildcard or a piped list.

## 1. Set the names

The checkout is on `factory/phase-1`, holds nothing uncommitted and is up to date:

```powershell
git fetch origin
git merge --ff-only origin/factory/phase-1
git status --porcelain                                   # prints nothing
$commit = git rev-parse HEAD
$stamp  = [DateTime]::UtcNow.ToString('yyyy-MM-dd_HHmm')
$office = Join-Path $env:TEMP "surl-gap-$stamp"          # the analysts' replies
"$commit`n$stamp`n$office"
```

## 2. Measure

```powershell
pwsh -NoProfile -File Gap/RunGapAnalysis.ps1 -Stamp $stamp -Commit $commit
```

It builds `surl`, measures this platform's schemes into `Gap/Measurements/protocols.json`, writes
`Gap/Scorecards/$stamp.md` and appends to `Gap/Scorecards/history.json`. It commits nothing.

- `-DryRun` prints the scorecard and leaves the repository's files as they were.
- `-SurlPath <surl.exe>` measures a `surl` already built from `$commit`.
- `-SkipMeasurement` scores the measurements already there.

The `behaviour` area is read from the pass-rate file's rows, not run here; this step does not update those rows.
`protocols` is measured only for the platform the script runs on.

## 3. Analyse

See what the measurement would add without any analyst:

```powershell
pwsh -NoProfile -File Gap/Tools/Write-GapFindings.ps1 -Stamp $stamp -Commit $commit -DryRun
```

`Would write` on a `GF` number that does not exist yet is a new cause. A report can group **only items no finding
lists yet**, so when there is no new cause, skip to step 4 unless Stewart asks for analysts.

Otherwise start `gap-behaviour`, `gap-protocols` or both with the Agent tool (`subagent_type`), for the areas with
new causes, never a fork, no `isolation`. Each prompt gives the commit, the stamp, the new items with their
platforms, and "End your reply with the report block of `Gap/Instructions/Report-Format.md`."

Save each whole final reply, unedited, with the Write tool as `$office\behaviour.md` and `$office\protocols.md`.
Then `git status --porcelain` must show only what step 2 wrote; if an analyst changed anything else, discard its
report and say so.

## 4. Write the findings

With no report:

```powershell
pwsh -NoProfile -File Gap/Tools/Write-GapFindings.ps1 -Stamp $stamp -Commit $commit
```

With reports, call the script through `-Command`, since `-File` passes `a,b` as one path. Name only the reports that
exist, with their full paths, and run it with `-DryRun` first:

```powershell
pwsh -NoProfile -Command "& ./Gap/Tools/Write-GapFindings.ps1 -Stamp $stamp -Commit $commit -ReportPath '$office\behaviour.md','$office\protocols.md'"
```

It files each new cause `open`, adds to an open finding with the same key, and closes or reopens findings by what
was measured. Read its warnings: a report with no parsable block is ignored, and its items are grouped by area and
reason instead.

## 5. File the tasks, then give each its `touches`

```powershell
pwsh -NoProfile -File Gap/Tools/New-TasksFromGaps.ps1 -WhatIf
pwsh -NoProfile -File Gap/Tools/New-TasksFromGaps.ps1
```

`-Id GF-0001,GF-0002` limits the run. It files `Close GF-####` for an open finding with no task and
`Re-close GF-####` for one whose tasks are all `Done` ([Gap/Triage.md](../../../Gap/Triage.md)). It commits nothing.

**Then add `touches` to every task just filed, before landing it.** The script files them with none, and a task whose
`touches` name no files runs alone and stalls every other lane. In each new file under `Tasks/Backlog`, with the Edit
tool, write the projects and files it will change into the front matter's `touches: [...]`, and replace the Context
line "Touches: none, ..." to match. Keep the list exact and small (`.claude/skills/task-board/SKILL.md`). Leave it
empty only for a task that really may change anything. Check the result:

```powershell
powershell -NoProfile -File .claude/skills/task-board/task-board.ps1 capacity
```

## 6. Land the tasks and the findings in one commit

Take the integrate queue and lock as the coordinator (`.claude/commands/task-run.md`, "Integration steps", with
`-TaskId coordinator`). Then commit `Gap/` and `Tasks/` by path, and:

```powershell
git fetch origin
git rebase origin/factory/phase-1
powershell -NoProfile -File .claude/skills/task-board/task-board.ps1 dedupe -Since origin/factory/phase-1
```

Write any renumbered task ID into its finding's `task`, `tasks` and Log, commit what `dedupe` changed,
`git push origin HEAD:factory/phase-1`, release the lock, and publish the board
(`powershell -NoProfile -File .claude/skills/task-board/publish-board.ps1`). The dashboard is published from
`factory/phase-1` by `gource.yml`.

## 7. Report to Stewart

The scorecard's lowest score and table, each new, closed and reopened finding with its severity and title, each task
filed, and any platform whose measurement is old.

## How a finding closes

Only a later measurement closes it: every item on each of its platforms measures `match`, or `excluded` with a
reason. `Write-GapFindings.ps1` then sets `closed`; a platform or item not measured closes nothing. A task reaching
`Done` closes nothing. A closed finding that measures `gap` or `unmeasured` again reopens with `regression: true`.
Stewart alone rejects one. [Gap/Findings/README.md](../../../Gap/Findings/README.md) is the rule.
