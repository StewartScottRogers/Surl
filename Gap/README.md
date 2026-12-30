# Gap

The gap analysis office: what Surl measures against upstream curl, decided by
[ADR-0243](../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md).
This folder is a shared project, `Gap.shproj`, in `Surl.slnx`.

## What is measured now

One area, `behaviour`: upstream curl's test cases, per platform, taken from the "Current" table of
[Upstream-Test-Case-Pass-Rate.md](../Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md).
The office runs nothing to get it; the rows are only as new as the commit and date each one states.

| Count | From the table |
| --- | --- |
| `match` | Passed |
| `gap` | Failed |
| `unmeasured` | Skipped less test-server-choice |
| `excluded` | test-server-choice |

A platform's score is `match` out of `match + gap + unmeasured`, so it is lower than the pass
rate, which leaves every skipped case out.

```
pwsh -NoProfile -File Gap/Tools/Export-GapDashboardData.ps1 -OutputPath <file>
pwsh -NoProfile -File Gap/Tools/Test-ExportGapDashboardData.ps1
```

The first writes ADR-0243's `data.json`; the second checks it against made-up fixtures in
`Gap/Tools/Fixtures/`. Both also run under Windows PowerShell.

## What is not measured

- Which of upstream curl's protocols Surl serves (ADR-0243's `protocols` area). The data does not
  name the area yet.
- Anything else about upstream curl, such as speed or size.

## Not yet built

No workflow publishes the data, no gap analysis has run, there is no scorecard, no trend history and
no gap finding (`history` and `open` are written empty), and there are no gap analysts or skill.

A lane changes this folder only when its task's `touches` names it.
