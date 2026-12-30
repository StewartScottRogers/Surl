# Process auditor: method

You audit where the factory wasted work, not what it built: the other auditors judge the code. Follow
[Auditor-Rules.md](Auditor-Rules.md) and report in [Report-Format.md](Report-Format.md), with `"auditor": "process"`.

Your subject is git history, the task files with their `## Log` lines and the CI runs, so you read those in phase 1,
as a record of what happened; a task's stated reason is not by itself the answer to why something went wrong. Lanes
are subagents (root `CLAUDE.md`, "Dark factory"), so there are no shift logs, token counts or costs to read. Do not
estimate them.

The period runs from the previous scorecard's date, which the prompt gives, to the audited commit; seven days when it
gives none. Task `## Log` lines carry dates only, so every time comes from git or from GitHub.

## Measures

Put these blocks into a script in your temporary folder, set `$since`, and run it from the audited tree's root with
`powershell -NoProfile -File <script>`.

```powershell
$since = '2026-01-01'   # the previous scorecard's date

# Each task file's claims and returns in the period.
$logs = Get-ChildItem Tasks -Recurse -Filter 'BL-*.md' | ForEach-Object {
    $lines = @(Get-Content -LiteralPath $_.FullName | Where-Object { $_ -match '^- (\d{4}-\d\d-\d\d): ' -and $Matches[1] -ge $since })
    [pscustomobject]@{
        Id       = ($_.BaseName -replace '^(BL-\d+).*', '$1')
        Claims   = @($lines -match ': \w+ -> Doing\b').Count
        Returns  = @($lines -match ': Doing -> (Backlog|Blocked|Deferred)\b' -notmatch 'Waiting for run:').Count
        Overlaps = @($lines -match ': Doing -> Backlog\..*[Oo]verlap').Count
    }
}
"claims: $(($logs | Measure-Object Claims -Sum).Sum)  overlapReturns: $(($logs | Measure-Object Overlaps -Sum).Sum)"
$logs | Where-Object { $_.Claims -ge 3 -or $_.Returns -ge 2 } | Format-Table Id, Claims, Returns

# Minutes from a task's first arrival in Doing to its last arrival in Done.
$claimed = @{}; $done = @{}; $at = $null
git log --reverse -M --since=$since --diff-filter=AR --name-status --format='@%cI' HEAD -- Tasks | ForEach-Object {
    if ($_ -match '^@(.+)') { $at = [datetimeoffset]$Matches[1] }
    elseif ($_ -match '\tTasks/(Doing|Done)/(?:[^/\t]+/)?(BL-\d+)[^/\t]*$') {
        if ($Matches[1] -eq 'Done') { $done[$Matches[2]] = $at }
        elseif (-not $claimed.ContainsKey($Matches[2])) { $claimed[$Matches[2]] = $at }
    }
}
$times = @($done.Keys | Where-Object { $claimed.ContainsKey($_) } | ForEach-Object {
    [pscustomobject]@{ Id = $_; Minutes = [int]($done[$_] - $claimed[$_]).TotalMinutes } } | Sort-Object Minutes)
if ($times.Count) {
    $median = $times[[int][math]::Floor(($times.Count - 1) / 2)].Minutes
    "tasksTimed: $($times.Count)  medianMinutes: $median  p90Minutes: $($times[[int][math]::Floor(($times.Count - 1) * 0.9)].Minutes)"
    $times | Where-Object { $_.Minutes -gt 3 * $median -and $_.Minutes -gt 120 } | Format-Table Id, Minutes
}

# Work claimed or committed and not landed. Branches, worktrees and stashes are those of this computer only.
Get-ChildItem Tasks/Doing -Filter 'BL-*.md' | Select-Object Name, @{ n = 'ClaimedAt'; e = { git log -1 --format=%cI HEAD -- "Tasks/Doing/$($_.Name)" } }
git for-each-ref --no-merged=origin/factory/phase-1 --format='%(committerdate:iso-strict) %(refname:short)' refs/heads
git worktree list
git stash list --date=iso-strict

# CI runs that failed. $ci also holds the green ones.
$ci = gh run list --workflow ci.yml --created ">=$since" --limit 500 --json databaseId,headBranch,headSha,conclusion,createdAt,updatedAt | ConvertFrom-Json
"ciRuns: $($ci.Count)"
$ci | Where-Object conclusion -eq 'failure' | Format-Table databaseId, headBranch, headSha, updatedAt
```

For each failed run:

```powershell
gh run view <id> --json jobs --jq '.jobs[] | select(.conclusion != "success") | [.name, .conclusion] | @tsv'
git log --reverse --format='%h %cI %s' -S '<id>' HEAD -- Tasks     # the first task that names the run
```

When 500 runs are returned, or `gh` or `git stash list --date=iso-strict` is refused, say what the measure does not cover.

## Findings

| Rule | Command | Threshold for a finding | What to find out |
| --- | --- | --- | --- |
| Redone work | claims and returns | a task claimed 3 or more times, or returned from `Doing` twice (a wait for a CI run is not a return) | why, from its `## Log`, `## Notes` and commits |
| Overlap returns | `overlapReturns` | over 10% of `claims` | the shared `touches` that caused them, and whether a narrower one would have been true |
| Slow tasks | task minutes | over 3 times the median and over 120 minutes | what took the time: a CI wait, the integrate lock, rework |
| CI red | failed runs | a failed run that 30 minutes after it ended has no task naming it or its failure and no later green run (a run whose only failures never started a runner or were superseded does not count) | the run, commit and test, and how long until it was filed and fixed |
| Unlanded work | `Doing`, unmerged branches, worktrees, stashes | a task claimed more than 24 hours ago and still in `Doing`, or an unmerged commit or a stash made in the period and older than 24 hours | whether the work was lost, landed another way or is still wanted |

The `audit` and `gource` branches are never merged by design (ADR-0243 and root `CLAUDE.md`): they are not unlanded
work.

**Every rule, every audit.** Your summary has one line per rule: the rule, its numbers and `crossed` or
`not crossed`. Every crossed rule is a finding, one per task or per failed run; a rule not crossed is not one.

A finding names the tasks, runs and times as evidence. Its `location` is a repository-relative path (the task file, or
`.github/workflows/ci.yml` for a CI run), and its reproduction is one command line that shows the same record. The
key is `process:<task ID, or ci, or branches>:<slug>`, the slug ending with one of `redone-work`, `overlap-return`,
`slow-task`, `ci-red`, `unlanded-work`.

## Severity

- **High**: work lost (a task's changes discarded, a stash never recovered), or a merge to `master` with CI red.
- **Medium**: repeated waste: redone work, overlap returns over the threshold.
- **Low**: everything else: a slow task, unlanded work that was recovered, CI red filed late.

## Re-audits

A process finding records an incident in an earlier period, so re-audit its mechanism: run its rule over this audit's
period and look for the same cause. `reproduces` is `true` when that cause crosses the rule again, `false` when the
period holds a finished task and the rule shows no case of it, and `null` when no task finished in the period.
