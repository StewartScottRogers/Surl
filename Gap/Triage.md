# Triage: from gap findings to tasks

How a finding of the gap analysis office becomes a task on the board
([ADR-0243](../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md), section 4). A gap is a
measurement, so no approval is asked: Claude files the tasks. In order:

1. **Measure.** `RunGapAnalysis.ps1`, then `Tools/Write-GapFindings.ps1` ([README.md](README.md)). The second files
   each new cause `open` and closes or reopens the others.
2. **File the tasks**, from the session Stewart talks to, never a lane:

   ```powershell
   powershell -NoProfile -File Gap/Tools/New-TasksFromGaps.ps1 -WhatIf
   powershell -NoProfile -File Gap/Tools/New-TasksFromGaps.ps1
   ```

   `-WhatIf` lists what would be filed and changes nothing. `-Id GF-0001,GF-0002` limits the run to the findings named.
   The script commits and pushes nothing.
3. **Land the tasks and the findings in one commit** on `factory/phase-1`: rebase, run
   `task-board.ps1 dedupe -Since <the commit rebased onto>`, and write any renumbered ID into its finding's `task`,
   `tasks` and Log.
4. **Stewart may reject any finding.** He alone sets `status: rejected`, with a `reason`; it gets no new task.
5. **A finding closes only on re-measurement** ([Findings/README.md](Findings/README.md#statuses-and-closing)), never
   because its task is Done.

How a finding maps to its task:

| Finding | Task |
| --- | --- |
| `open`, no task | `Close GF-####: <title>`; the finding's `task` and `tasks` name it |
| `open`, every task Done | `Re-close GF-####: <title>`, appended to `tasks` |
| `open`, a task in Backlog, Doing, Blocked or Deferred | None; an ID the finding does not name is recorded |
| `open`, a named task not on the board | None; the run says so |
| `closed` or `rejected` | None |
| Severity Critical or High | Priority High |
| Severity Medium | Priority Normal |
| Severity Low | Priority Low |
| Area `protocols` | Pipeline `protocol` |
| Area `behaviour` | Pipeline `feature` |

A finding's tasks are the IDs in its `tasks` and every board task, archives included, titled `Close GF-####:` or
`Re-close GF-####:` for it. A gap finding names no files, so its task has no `touches` and runs alone.

The script does not check when the findings were last measured: run it after step 1, or a task finished since then
gets a `Re-close` that was not yet earned.
