---
description: Claim the next ready task (or a named one) from the Tasks board, deliver it through its pipeline, and file it as Done or Blocked.
argument-hint: [BL-### | all] — empty takes the next ready task; all keeps going until none is ready
---
Work the task board. Argument: **$ARGUMENTS**

Read `.claude/skills/task-board/SKILL.md` first; its rules are binding. `$TB` below
means
`powershell -NoProfile -ExecutionPolicy Bypass -File .claude/skills/task-board/task-board.ps1`.

## 1. Select
- **A task ID was given:** use it. The script will refuse the claim if the task is
  assigned to Stewart, waiting on dependencies, or in a state that cannot move to
  `Doing`; report its reason and stop.
- **Empty or `all`:** `$TB next`. If it prints `No task is ready.`, run `$TB status`,
  report why nothing is ready (waiting on dependencies, waiting on Stewart, or
  blocked, and on what), and stop.

## 2. Claim
If the task is already in `Doing` because a dark factory lane claimed it for this run,
skip the move. Otherwise `$TB move -Id <ID> -To Doing` before touching any other file. Then read the task file
at its new path. It is the specification: its `Goal`, `Context` and
`Acceptance criteria` are what "done" means.

## 3. Deliver, by the task's `pipeline`
- `feature`: run the `/feature` stages, with the task file's `Goal`, `Context` and
  `Acceptance criteria` as the feature text, given verbatim to `protocol-architect`.
  The acceptance criteria are gates in addition to each stage's own gate.
- `protocol`: run the `/protocol` stages for the scheme the task names, on the same
  terms.
- `docs`: delegate to `align-and-document` with the task file, then invoke the `verify`
  skill if it touched any `.cs` or project file.
- `direct`: make the change yourself, then invoke the `verify` skill.

As you go, record the plan's summary and anything learned under the task's `Notes`,
and tick each acceptance box as you verify it.

## 4. File the outcome
A task never stays in `Doing` when you finish. It ends in one of these:
- **Finished.** Every box is ticked and every gate is green:
  `$TB move -Id <ID> -To Done -Reason "<one line: what now works>"`.
- **Cannot finish.** A gate cannot be passed without a decision, an approval, an ADR,
  or work outside this task:
  `$TB move -Id <ID> -To Blocked -Reason "<what blocks it, and who can clear it>"`.
  If the blocker is itself work, have `task-planner` file it first, then add its ID to
  this task's `depends-on`.
- **Needs a CI run only.** A result you cannot produce on Windows (curl-port-phase-7,
  ci.yml with attempts=2) is never a reason to block for Stewart. Dispatch it yourself on
  the shift branch, never master:
  `.claude/skills/task-board/dispatch-workflow.ps1 -Id <ID> -Workflow <name> -Ref <shift branch> [-WorkflowInput name=value]`,
  then `$TB move -Id <ID> -To Blocked -Reason "Waiting for run:<id> (<workflow>)"` with no
  mention of Stewart. The shift moves the task back to Backlog when the run completes,
  with its conclusion in the Log.
- **Follow-up work found** (an option still unimplemented, an edge case set aside):
  have `task-planner` file it as new tasks. Never widen the current task to absorb it.

## 5. Repeat or report
With `all`, go back to step 1 until nothing is ready or a task ends `Blocked`. Stop at
the first `Blocked` so the user sees it before more work piles on top.

For each task, report its ID, its outcome, what now works, the projects touched, test
counts, and the IDs of any tasks filed. Do not commit unless the user asks.

## Integration steps (dark factory lane; ADR-0202)
A lane that works a claimed task in its own worktree lands it on `factory/phase-1` with a
short lock: verify outside, confirm inside. The coordinator pastes the block below into
each subagent brief; keep the two in step.

```
BOARD STEPS. Stewart manages the work from the board page, so say what you are doing each time it changes
(reading, writing tests, writing code, whole fast suite, coverage, waiting for the lock, integrating), before you start it:
   powershell -NoProfile -File .claude\skills\task-board\publish-board.ps1 -Id <ID> -Step "<a few plain words>"
   A failure to publish never stops your work. After the task is moved and pushed, run it once without -Id and -Step.
DELETING. Never delete with a wildcard or by piping a list into a delete. List the exact items by full path, read the
list, then delete those items by name in a separate command (Remove-Item -LiteralPath). See CLAUDE.md, "Things to never do".
SHARED SCRATCHPAD. The session scratchpad is shared by every lane. Put your task ID in the name of each file you keep there
(BL-1234-fast.txt), or two lanes write into one log and both read a wrong result.
INTEGRATION STEPS (short lock, ADR-0202). Use PowerShell only.
A. Outside the lock (as long as it takes; others keep landing meanwhile):
   1. git fetch origin; git rebase origin/factory/phase-1 (resolve conflicts here).
   2. dotnet build Surl.slnx -warnaserror must be clean; dotnet test Surl.slnx --filter
      "TestCategory!=Integration" green (count every project's Passed!/Failed! line; after
      any fix rerun the whole fast suite); dotnet format Surl.slnx --verify-no-changes must exit 0.
   3. $verified = git merge-base HEAD origin/factory/phase-1 (the head you rebased onto; not rev-parse
      of origin's ref, which another lane's fetch moves in every worktree).
B. Queue, then acquire the lock (first come, first served; ADR-0202 Amendments 2 and 4). Foreground
   only, never a loop or background job. The script finds the queue and the lock itself, in
   <main checkout>.lanes, from any worktree:
   1. $ticket = powershell -NoProfile -File .claude\skills\task-board\integrate-queue.ps1 take -TaskId <ID>
      (take it as soon as step A3 is done).
   2. Ask: powershell -NoProfile -File .claude\skills\task-board\integrate-queue.ps1 turn -Ticket $ticket
      It prints YES (yours is the oldest) or NO <n> of <m>; on NO run Start-Sleep 20 on its own and ask
      again (each ask is your heartbeat; a ticket silent for 300 s is removed as stale, and "GONE"
      means take a new ticket). Do not touch the lock until it says YES.
   3. On YES acquire the lock, as a command of its own, in the foreground:
      powershell -NoProfile -File .claude\skills\task-board\integrate-queue.ps1 acquire -TaskId <ID>
      Never put anything after it in the same command and never pipe it: PowerShell carries on past
      a refusal. ACQUIRED (exit 0) means the lock is yours, recorded under <ID>, and your ticket is
      removed. REFUSED (exit 3) means another holds it: Start-Sleep 20, retry this step (your ticket
      is kept). Do not make or remove integrate.lock by hand. Leave no timers running. Note the time
      you got the lock.
   When you give up or abort before getting the lock, remove your ticket
   (integrate-queue.ps1 remove -Ticket $ticket, passing $ticket exactly as take printed it).
C. Inside the lock, keep it short:
   1. git fetch origin.
   2. If git rev-parse origin/factory/phase-1 equals $verified, nothing moved: run
      .claude\skills\task-board\task-board.ps1 dedupe -Since origin/factory/phase-1, move
      the task (task-board.ps1 move -Id <ID> -To Done -Reason "..."), commit, and
      git push origin HEAD:factory/phase-1.
   3. If it moved: git rebase origin/factory/phase-1.
      - Conflict: git rebase --abort, RELEASE THE LOCK (D), resolve outside (back to A), start over.
      - Clean: run dedupe -Since origin/factory/phase-1; dotnet build Surl.slnx -warnaserror
        (incremental, must be clean); then
        powershell -NoProfile -File Test-AffectedProjects.ps1 -From $verified
        (runs only the test projects Get-AffectedProjects.ps1 names for $verified..HEAD, or the
        whole fast suite when it prints "# FULL SUITE REQUIRED"; it must end "TESTS PASSED");
        move the task, commit, push origin HEAD:factory/phase-1.
      - Push rejected: still holding the lock, repeat C from step 1.
   4. A failure you cannot fix in about a minute: release the lock (D), fix outside, start over
      (take a new ticket when you are ready again).
D. Before removing the lock, prove the push landed: git fetch origin, then
   git rev-parse origin/factory/phase-1 must equal git rev-parse HEAD. Run git and task-board.ps1
   on their own; never pipe them into tail, head or other Unix tools (PowerShell has none, and a
   failed pipe hides a push that never ran).
   Release the lock only after the push succeeded or when giving up:
   powershell -NoProfile -File .claude\skills\task-board\integrate-queue.ps1 release -TaskId <ID>
   It prints RELEASED, or REFUSED and changes nothing when the lock is not recorded as yours; never
   remove it any other way. Report how many seconds you held it, which path (unmoved or moved), and
   the affected-set status line.
```

The coordinator starts no new lane while 3 or more lanes wait for the lock (the tickets `integrate-queue.ps1 list` prints; ADR-0202 Amendment 3), and takes a ticket and the lock for its own pushes to `factory/phase-1` (`-TaskId coordinator`). It times the first 10 integrations after ADR-0202 lands (median and p90 of the
lock hold), runs the whole fast suite at least every 10 integrations and before each frozen
merge pull request, and relies on CI on three operating systems before every merge to `master`.
