---
name: audit-office
description: How to run an audit of Surl with the audit office and triage its AF findings, step by step. Use when Stewart asks for an audit, before a release, when accepted findings wait for a re-audit, or when handling a finding. The interactive or coordinating session only; a lane or subagent never runs it.
---
# Run the audit office

Five independent auditors judge one commit of Surl, and `audit-seeder` first plants known defects in it, so each
auditor's catch rate is measured ([ADR-0243](../../../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md);
[Audit/README.md](../../../Audit/README.md) maps the folder and states the limits).

**Only the session Stewart talks to runs this.** A lane or any other subagent never runs an audit or any step below.
There is no `RunAudit` script, herdr tab or `claude -p` process, and no standing accept.

**Only Stewart accepts or rejects a finding** (and defers or blocks one). Claude never makes those moves on its own
judgement.

## When an audit is due

- when Stewart asks;
- before a release;
- when an accepted finding has all its tasks `Done` and no re-audit since.

Nothing schedules one, and an audit blocks neither a merge nor a release.

## Rules for the whole run

- Commands are PowerShell, run from the main checkout's root. Variables do not survive between tool calls: print
  the values of step 1 and set them again in each call that uses them.
- The seeder, the auditors and any running lanes count together against the limits in root `CLAUDE.md`: at most 9
  subagents and 64 GB of RAM.
- Never force push. Never delete with a wildcard or a piped list; remove each worktree by name.
- The throwaway tree holds planted defects. Commit and push nothing from it, and remove it (step 9) even when the
  audit fails.
- Nothing you write to an auditor may mention a plant, the manifest or the seeder's reply.

## 1. Set the names

```powershell
git fetch origin
$root   = git rev-parse --show-toplevel
$commit = git rev-parse origin/factory/phase-1     # or the commit Stewart names, as a full SHA
$stamp  = Get-Date -Format 'yyyy-MM-dd_HHmm'
$audit  = "$root.audit"                            # worktree of the audit branch, beside the checkout
$temp   = Join-Path $env:TEMP "surl-audit-$stamp"          # the tree and the auditors' own folders
$office = Join-Path $env:TEMP "surl-audit-$stamp-office"   # manifest and replies; no auditor is told of it
$tree   = Join-Path $temp 'tree'
$seed   = Get-Random -Minimum 1 -Maximum 2147483647
"$root`n$commit`n$stamp`n$audit`n$temp`n$office`n$tree`n$seed"
```

Run the scripts from a checkout that is up to date with `origin/factory/phase-1`.

## 2. Make the `audit` branch worktree

`git worktree list` must not already show `$audit`; if it does, or the folder exists, find out why first.

```powershell
git show-ref --verify --quiet refs/heads/audit
if ($LASTEXITCODE -eq 0) { git worktree add $audit audit; git -C $audit merge --ff-only origin/audit }
else { git worktree add --track -b audit $audit origin/audit }
```

A refused fast-forward means unpushed or diverged work on `audit`: settle it without discarding anything.

## 3. Read what the last audit left

```powershell
Get-ChildItem -LiteralPath "$audit\Audit\Scorecards" -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
Select-String -Path "$audit\Audit\Findings\AF-*.md" -Pattern '^status: accepted' -List | ForEach-Object Path
```

From the newest scorecard take its date and audited commit (none on the first audit). Every `accepted` finding is
re-audited by its own auditor: note its `id`, `title`, `## Evidence` location and `## Reproduction`. The files those
findings name are the seeder's **avoided files**.

Decide which auditors run: all five unless Stewart narrows it. An auditor left out re-audits nothing.

## 4. Make the throwaway tree

```powershell
[void] (New-Item -ItemType Directory -Path $temp, $office, "$office\replies")
git worktree add --detach $tree $commit
```

## 5. Seed it

Start one Agent with `subagent_type: audit-seeder` (no `isolation`, not a fork), and wait for it. Its prompt gives
exactly what [audit-seeder.md](../../agents/audit-seeder.md) asks for:

- worktree `$tree`, commit `$commit` (full SHA), manifest path `$office\manifest.json`, seed `$seed`;
- how many defects: 8, never fewer than the auditors that run and never more than 10;
- the auditors that run, the previous scorecard's date, and the avoided files of step 3.

Then check it, before any auditor starts:

```powershell
Test-Path -LiteralPath "$office\manifest.json"    # True
git -C $tree status --porcelain                   # prints nothing
git -C $tree rev-parse HEAD                       # is $commit
```

If a check fails, do not audit: remove the tree (step 9) and say why. Report any auditor the manifest lists in
`unseeded`.

## 6. Run the auditors

Start each with the Agent tool, `subagent_type: audit-quality`, `audit-security`, `audit-conformance`,
`audit-truthfulness` or `audit-process`, in the background, never a fork, no `isolation`, and no `model` (each
definition names its own). `audit-security`, `audit-conformance` and `audit-truthfulness` build in the same tree,
so run those three one at a time; `audit-quality` and `audit-process` may run beside them.

Each prompt gives, and gives nothing about the work being audited beyond it:

- the tree `$tree` and the commit `$commit`;
- its own temporary folder, `$temp\work-<auditor>` (make it first);
- the previous scorecard's date and commit, or that there is none;
- the findings **of that auditor** to re-audit, each with `id`, title, location and reproduction, and nothing from
  their `## Re-audits` or `## Log`; or that there are none;
- "End your reply with the report block of `Audit/Instructions/Report-Format.md`."

When each finishes, save its whole final reply, unedited, with the Write tool as `$office\replies\<auditor>.md`
(`quality.md`, `security.md`, `conformance.md`, `truthfulness.md`, `process.md`). Then check the tree again:

```powershell
git -C $tree status --porcelain    # prints nothing
git -C $tree rev-parse HEAD        # is $commit
```

An auditor that changed the tree is unreliable: name it in `-Unreliable` in step 7. When several ran and it cannot
be told which did it, name them all.

## 7. Write the findings and the scorecard

```powershell
powershell -NoProfile -File Audit/Tools/Write-AuditFindings.ps1 -ReportDirectory "$office\replies" -AuditCheckout $audit -Commit $commit -Scorecard "$stamp.md" -PlantedManifest "$office\manifest.json"
```

Add `-Unreliable quality,security` with the auditors step 6 found unreliable. Always pass `-PlantedManifest`:
without it planted defects are filed as real findings. The script adds auditors that missed a plant to the
unreliable ones itself.

If it refuses a reply that does not match the report format, it has written nothing. Ask that auditor to send its
reply again and save that; never repair a report yourself. An auditor with no reply counts as unreliable.

## 8. Commit and push the `audit` branch

Read the scorecard and each new finding first. A finding that is one of the plants in other words is a limit the
README states: tell Stewart, so that he can reject it.

```powershell
git -C $audit status --short
git -C $audit add -- Audit/Findings Audit/Scorecards
git -C $audit commit -m "audit: scorecard of $stamp"    # end it with the session's attribution lines
git -C $audit push origin HEAD:audit
```

A rejected push means `audit` moved, usually by Stewart's buttons on the board page. Run
`git -C $audit pull --rebase origin audit` and push again. On a conflict keep his status, reason and log line; never
discard his move and never force push.

`audit` is never merged into any branch, never deleted and never force pushed.

## 9. Remove the worktrees

`git worktree list` shows what is left. Remove each by its full path, the quality auditor's mutation copy first if it
is still there (`$temp\work-quality\mutant`):

```powershell
git worktree remove --force "$temp\work-quality\mutant"    # only when the list shows it
git worktree remove --force $tree
```

Remove the `audit` worktree only after `git fetch origin` shows `git rev-parse origin/audit` equal to
`git -C $audit rev-parse HEAD`, and without `--force`:

```powershell
git worktree remove $audit
```

The two temporary folders may be left to Windows' cleanup.

## 10. Report to Stewart

Give the scorecard's table, each new finding's ID, severity and title, each re-audit's outcome, and every
unreliable or unseeded auditor. New findings are `proposed` and wait for him.

## Triage

[Audit/Triage.md](../../../Audit/Triage.md) and [Audit/Findings/README.md](../../../Audit/Findings/README.md) are
the rules.

**Stewart decides.** He moves a finding with the board page's Audit tab, or by telling a session which status to
set. When he tells you, in the `audit` worktree (step 2) set that finding's `status` and `reason`, append
`- <yyyy-MM-dd>: <old> -> <new>. <reason>` under `## Log` (for his close of an `accepted` finding also `closed`,
`closed-how: stewart` and `closed-by: stewart`), then commit and push as in step 8.

**Accepted findings become tasks** in one of two ways:

- **The page:** the release button on the Audit tab, which runs `.github/workflows/release-approved-findings.yml`.
  It files the tasks and lands both branches itself; pull `factory/phase-1` afterwards.
- **The script**, when Stewart asks a session, with the `audit` worktree of step 2 and the checkout on
  `factory/phase-1`, up to date:

  ```powershell
  powershell -NoProfile -File Audit/Tools/New-TasksFromAcceptedFindings.ps1 -FindingsFolder "$audit\Audit\Findings" -WhatIf
  powershell -NoProfile -File Audit/Tools/New-TasksFromAcceptedFindings.ps1 -FindingsFolder "$audit\Audit\Findings" -Id AF-0001,AF-0002
  ```

  Without `-Id` it files every accepted finding that is due a task, a `Re-fix AF-####` included. It commits
  nothing. Land the tasks first: take the integrate queue and lock as the coordinator
  (`.claude/commands/task-run.md`, "Integration steps", with `-TaskId coordinator`), commit `Tasks/`, then:

  ```powershell
  git fetch origin
  git rebase origin/factory/phase-1
  powershell -NoProfile -File .claude/skills/task-board/task-board.ps1 dedupe -Since origin/factory/phase-1
  ```

  Write any renumbered task ID into its finding's `task` and `tasks`, commit what `dedupe` changed, push
  `factory/phase-1`, release the lock, and only then commit and push the findings on `audit` (step 8). If the task
  push fails, push no finding.

A finding closes only when a later audit's re-audit says it no longer reproduces, or when Stewart closes it. A task
reaching `Done` closes nothing.
