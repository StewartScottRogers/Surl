# Triage: from findings to tasks

How a finding the audit office raised becomes a task on the board
([ADR-0243](../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md)). In order:

1. **Findings arrive `proposed`**, one file each, on the `audit` branch
   ([Findings/README.md](Findings/README.md)). [Tools/Write-AuditFindings.ps1](Tools/Write-AuditFindings.ps1) writes them
   from the auditors' replies, records each re-audit and writes the audit's scorecard; it commits and pushes nothing.

   ```powershell
   powershell -NoProfile -File Audit/Tools/Write-AuditFindings.ps1 -ReportDirectory <replies> -AuditCheckout <audit>
   ```
2. **Stewart decides each one.** He accepts, defers or blocks it; a deferred finding goes back to
   `proposed` or is rejected, and a blocked one goes back to `proposed`
   ([Moves](Findings/README.md#moves)). Each move sets `status` and `reason` and adds a `## Log`
   line. Claude never makes his moves on its own judgement.
3. **Accepted findings become tasks**, filed by
   [Tools/New-TasksFromAcceptedFindings.ps1](Tools/New-TasksFromAcceptedFindings.ps1). `<audit>` is a
   worktree of the `audit` branch, beside the checkout; `-BoardRoot` is the checkout whose board gets
   the tasks, by default the one holding the script.

   ```powershell
   powershell -NoProfile -File Audit/Tools/New-TasksFromAcceptedFindings.ps1 -FindingsFolder <audit>/Audit/Findings -WhatIf
   powershell -NoProfile -File Audit/Tools/New-TasksFromAcceptedFindings.ps1 -FindingsFolder <audit>/Audit/Findings -Id AF-0001,AF-0002
   ```

   `-WhatIf` lists what would be filed and changes nothing. `-Id` limits the run to the findings
   named; without it every accepted finding with no task gets one. The script commits and pushes
   nothing.
4. **The two branches land apart.** Commit and push the new tasks on `factory/phase-1` first: rebase
   onto it, run `task-board.ps1 dedupe -Since <the commit rebased onto>`, and write any renumbered ID
   into its finding's `task` and `tasks`. Then commit and push the findings on `audit`. If the task
   push fails, push no finding. If only the finding push fails, run the script again: it finds the
   task already titled `Fix AF-####:` on the board, records its ID and files nothing.
5. **A finding closes only by re-audit or by Stewart**
   ([How a finding closes](Findings/README.md#how-a-finding-closes)), never because its task is Done.
   Filing `Re-fix AF-####` for a fix a re-audit finds did not hold is not yet built (BL-3156).

How a finding maps to its task:

| Finding | Task |
| --- | --- |
| `accepted`, `task: none` | Title `Fix AF-####: <title>`; the finding's `task` and `tasks` both name it |
| Any other status, or has a task | Nothing |
| Severity Critical or High | Priority High |
| Severity Medium | Priority Normal |
| Severity Low | Priority Low |
| Auditor truthfulness | Pipeline `docs` |
| Auditor process | Pipeline `direct` |
| Any other auditor | Pipeline `feature` |
| The files its location names (the `Surl.*` project or folder when a named file no longer exists) | `touches`; none when it names nothing in the checkout, so the task runs alone |
