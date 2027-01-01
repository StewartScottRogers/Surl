# Gap

The gap analysis office: what Surl measures against upstream curl, decided by
[ADR-0243](../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md).
This folder is a shared project, `Gap.shproj`, in `Surl.slnx`.

## Run a gap analysis

The session Stewart talks to runs it from the [gap office skill](../.claude/skills/gap-office/SKILL.md), never a lane:
measure, analyse, write findings, file tasks. The analysts `gap-behaviour` and `gap-protocols`
(`.claude/agents/gap-*.md`) are read-only; they group new gaps by cause, following [Instructions/](Instructions/).
The measuring step alone is:

```
pwsh -NoProfile -File Gap/RunGapAnalysis.ps1
```

It builds `surl`, measures this platform's schemes into `Measurements/protocols.json`, counts every
area and platform, writes `Scorecards/<yyyy-MM-dd_HHmm>.md` and appends to `Scorecards/history.json`
one entry per measured platform and stamp. A platform that already has an entry with that stamp gets
no second one. `-DryRun` prints the scorecard and leaves the repository's files as they were;
`-SurlPath` measures a `surl` already built; `-SkipMeasurement` scores the measurements already in
`Measurements/protocols.json`. It commits and pushes nothing: commit what it wrote.

## What is measured now

Two areas, `behaviour` and `protocols`.

`behaviour`: upstream curl's test cases, per platform, taken from the "Current" table of
[Upstream-Test-Case-Pass-Rate.md](../Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md).
The office runs no test case to get it; the rows are only as new as the commit and date each one states.

| Count | From the table |
| --- | --- |
| `match` | Passed |
| `gap` | Failed |
| `unmeasured` | Skipped less `excluded` |
| `excluded` | test-server-choice, and the skip reasons that give no verdict |

Those reasons, their platforms and why are in
[Baselines/behaviour-exclusions.json](Baselines/behaviour-exclusions.json)
([ADR-0245](../Documentation/Planning/Decisions/ADR-0245-every-debug-case-runs-with-the-debug-build-where-one-is-pinned.md));
today they are `precheck`
([ADR-0252](../Documentation/Planning/Decisions/ADR-0252-the-precheck-is-answered-where-it-can-be.md)), `debug-build` (ADR-0245), `unittest` ([ADR-0253](../Documentation/Planning/Decisions/ADR-0253-the-unit-test-cases-are-excluded-from-the-gap-score.md); its count and `libtest`'s include the cases [ADR-0254](../Documentation/Planning/Decisions/ADR-0254-a-part-outside-every-section-is-left-unread-as-upstream-leaves-it.md) made parse), `no-server-half`
([ADR-0249](../Documentation/Planning/Decisions/ADR-0249-the-cases-with-no-server-half-are-excluded-from-the-gap-score.md)), `postcheck` ([ADR-0251](../Documentation/Planning/Decisions/ADR-0251-the-cases-whose-postcheck-the-runner-does-not-play-are-excluded-from-the-gap-score.md)), `perl-command`
([ADR-0250](../Documentation/Planning/Decisions/ADR-0250-the-cases-whose-command-is-a-perl-script-are-excluded-from-the-gap-score.md)), `libtest`
([ADR-0248](../Documentation/Planning/Decisions/ADR-0248-every-libtest-case-runs-where-the-libtests-binary-is-pinned.md)), `feature-missing:<name>`
([ADR-0247](../Documentation/Planning/Decisions/ADR-0247-a-case-the-reference-build-lacks-a-feature-for-runs-with-another-pinned-build-of-the-release.md)) and `disabled-upstream`
([ADR-0246](../Documentation/Planning/Decisions/ADR-0246-the-cases-upstream-disables-are-excluded-from-the-gap-score.md)).

A platform's score is `match` out of `match + gap + unmeasured`, so it is lower than the pass
rate, which leaves every skipped case out.

`protocols`: the URL schemes the pinned `curl` builds of `UpstreamCurlBuilds.json` list, each
tried by starting a built `surl` on `<scheme>://127.0.0.1:0`, with `--self-signed` or
`--throwaway-hostkey` where the scheme needs one. `match` says `surl` reported listening for the
scheme; it is not proof of how it behaves. `gap` keeps `surl`'s exit code and message, `unmeasured`
is a scheme `surl` could not be started for, and `excluded` is one no server answers, each with
its reason in [Baselines/scheme-exclusions.json](Baselines/scheme-exclusions.json). The result is
committed in [Measurements/protocols.json](Measurements/protocols.json), one entry per platform
with the commit and date measured; a platform with no entry is not measured. Measure again with:

```
dotnet build Application/Surl.Console -o <folder>
pwsh -NoProfile -File Gap/Tools/Measure-SchemeGap.ps1 -SurlPath <folder>/surl.exe
```

That measures the platform it runs on. For all six there is the `protocols-gap` job of
[ci.yml](../.github/workflows/ci.yml), which runs only on a dispatch with `protocols_gap=true`, and such a
dispatch skips the other jobs:

```
gh workflow run ci --ref <branch> -f protocols_gap=true
```

Each leg uploads an artifact `protocols-gap-<platform>`, a `protocols.json` with that platform's entry only. Copy
each entry into `Measurements/protocols.json`; the job commits nothing.

```
pwsh -NoProfile -File Gap/Tools/Export-GapDashboardData.ps1 -OutputPath <file>
pwsh -NoProfile -File Gap/Tools/Test-ExportGapDashboardData.ps1
```

The first writes ADR-0243's `data.json`, with `history` from `Scorecards/history.json` and `open` from the open
findings; the second checks it and `RunGapAnalysis.ps1`'s records against made-up fixtures in
`Gap/Tools/Fixtures/`. Both also run under Windows PowerShell.

The `gaps-page` job of [gource.yml](../.github/workflows/gource.yml) runs the first on a run of
`factory/phase-1` and publishes its output as `gaps/data.json` on the `gource` branch, beside the dashboard
page, [`.github/gaps/site/index.html`](../.github/gaps/site/index.html), as `gaps/index.html`. It publishes
what is committed there; it measures nothing.

## Findings

```
pwsh -NoProfile -File Gap/Tools/Write-GapFindings.ps1
pwsh -NoProfile -File Gap/Tools/Test-WriteGapFindings.ps1
```

The first records every `gap` and `unmeasured` item as a finding in [`Findings/`](Findings/README.md), one per cause,
and closes or reopens findings by what is measured; `-DryRun` writes nothing, `-ReportPath` groups by analysts'
report blocks, and without one a cause is one area and reason. `behaviour`'s items are the skip reasons of the
pass-rate file's second table, plus `failed`. It warns when a platform's reasons do not add to its Skipped. The
second checks it on made-up measurements. `RunGapAnalysis.ps1` does not run it: run it after that. It commits
nothing.

## From a measurement to tasks

A run goes in this order, from the repository root:

```
pwsh -NoProfile -File Gap/RunGapAnalysis.ps1
pwsh -NoProfile -File Gap/Tools/Write-GapFindings.ps1
pwsh -NoProfile -File Gap/Tools/New-TasksFromGaps.ps1
```

The third files a `Close GF-####` task for each open finding with no task, and `Re-close GF-####` for one whose tasks
are all Done; `-WhatIf` lists them and changes nothing. [Triage.md](Triage.md) says how it decides. It files them with
no `touches`, and a task whose `touches` name no files runs alone and stalls every other lane, so whoever files them
adds `touches` before landing them.
`pwsh -NoProfile -File Gap/Tools/Test-NewTasksFromGaps.ps1` checks it on a throwaway board.

## What is not measured

- How Surl behaves in a scheme it listens for, beyond what `behaviour`'s test cases run.
- Anything else about upstream curl, such as speed or size.

A lane changes this folder only when its task's `touches` names it.
