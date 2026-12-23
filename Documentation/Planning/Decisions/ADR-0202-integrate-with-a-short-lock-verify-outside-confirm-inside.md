# ADR-0202 — A lane integrates with a short lock: verify outside it, confirm inside it

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2546, from
  `Documentation/Planning/Project-Split-Plan.md` (section 1.1 evidence, recommendation N1, task A2). Stewart gave the go
  for the plan on 2026-12-10.
- **Amends:** the integration step of [ADR-0029](ADR-0029-the-live-task-board-page-reads-the-task-tree-and-a-board-branch-status-json.md)
  and [ADR-0047](ADR-0047-lanes-auto-paces-dark-factory-lanes-to-the-usage-windows-the-board-and-the-machine.md) (the
  integrate lock `<repo>.lanes\integrate.lock` held from fetch to push), as the Claude-session coordinator of 2026-12-03
  runs it (root `CLAUDE.md`, "Dark factory - Integration").

## Context

Measured in the plan (section 1.1): median claim-to-done 17 minutes, merged-task gaps with a median of 4.4 minutes, a ceiling
of about 15 landings an hour. The lock covers fetch, rebase, `dedupe`, a whole-solution build and the whole fast suite, so
one lane's build and tests keep every other lane waiting. `Get-AffectedProjects.ps1` (BL-2545) now names the projects a range
of commits changes or reaches through `ProjectReference`, and says when the whole suite is required.

## Decision

1. **Verify outside the lock.** A lane fetches, rebases onto `origin/factory/phase-1`, resolves any conflict, runs a clean
   whole-solution `dotnet build Surl.slnx -warnaserror` and the whole fast suite, and records the **verified base**: the SHA
   of `origin/factory/phase-1` it rebased onto.
2. **Acquire the lock only to confirm.** The acquire snippet is unchanged: `New-Item -ItemType Directory
   <repo>.lanes\integrate.lock` without `-Force`, in the foreground; success means the lane owns it, "already exists" means
   wait with a sleep-only timer and retry; never a background loop (a poll loop once locked itself out for 33 minutes).
3. **Inside the lock, fetch again.**
   - **Origin has not moved** (it is still the verified base): run `task-board.ps1 dedupe -Since origin/factory/phase-1`,
     move the task, commit, push `HEAD:factory/phase-1`, release the lock. Nothing else changed, so what was verified is what
     lands. Expected hold: well under a minute.
   - **Origin moved:** rebase onto it. On a conflict, `git rebase --abort`, release the lock, resolve outside, and start over
     at step 1. On a clean rebase: `dedupe`, a whole-solution `dotnet build Surl.slnx -warnaserror` (incremental, so it
     costs only what changed), then `Test-AffectedProjects.ps1 -From <verified base>`, which runs only the test projects
     `Get-AffectedProjects.ps1` names for the range from the verified base to the new head, or the whole fast suite when that
     script says the full suite is required (a solution-wide file or `Surl.Protocol.Abstractions` changed). Then move the
     task, commit, push, release. If the push is rejected the lane is still inside the lock, so it repeats this step.
4. **`dedupe` stays under the lock**, because task IDs are only unique once the rebase onto the latest head is final.
5. **The lock is removed only by the lane that made it, after a successful push or when giving up**, as before.
6. **Lock time is logged.** The lane reports how many seconds it held the lock; the coordinator times the first 10
   integrations after this lands (median and p90) to check the estimate of 0.5 to 2.5 minutes against the old 4 to 5.
7. **Safety nets stay:** CI on Windows, Linux and macOS for the exact commit before every merge to `master`, and the
   coordinator runs the whole fast suite at least every 10 integrations and before each frozen merge pull request.

## What is safe, and what risk remains

- Safe: a textual conflict (the rebase stops), a change to a project and everything that references it (the affected set
  is the reverse `ProjectReference` closure, and the build of the whole solution runs under the lock), a solution-wide or
  abstractions change (full suite).
- Remaining risk: a **semantic conflict between two changes the affected set does not connect**, for example two lanes
  changing behaviour in sibling projects that meet only at run time through configuration, a data file or a shared
  convention that is not a project reference, or an `Integration`-category test. Each lane's own tests passed against its
  own base, and the other lane's tests were not rerun against the merged result. Such a break reaches `factory/phase-1` and
  is caught by the coordinator's periodic whole-suite run or by CI on three operating systems before it can reach `master`;
  it then costs a follow-up task, not a broken `master`.
- The range `verified base .. new head` includes the lane's own commits as well as the newcomers', so the affected set
  over-approximates; that errs on the safe side.

## Consequences

Landings no longer wait behind another lane's whole fast suite; a lane that finds origin moved pays an incremental build and
a few test projects. `Test-AffectedProjects.ps1` makes the "affected projects only" step one reliable command.


---

## Amendment 1 (2026-12-11): what the first 26 integrations measured, and what changes

- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2603.
- **Evidence:** the lanes' own reports as the coordinator received them for BL-2575 to BL-2601 (2026-12-10 21:14 to
  2026-12-11 00:50, local time UTC-7), checked against `git log origin/factory/phase-1` push times and each task's Log.
  Up to 9 lanes ran at once and the machine reached about 73 dotnet processes. The ADR's own check (Decision 6, the
  first 10 integrations) is this amendment.

### Every integration of the batch

"Wait" is the time from asking for the lock to getting it. "est" marks a figure rebuilt from the lane's report and push
times, not read from a clock; "unknown" means no lane or log gave one, and the figure is left out of the statistics below
rather than guessed. Hold is the final, successful hold. Aborted holds are named in the same cell and not counted.

| Task | Lock wait | Hold | Path | Affected set |
|---|---|---|---|---|
| BL-2575 | none | ~46 s | unmoved | 0 projects (docs) |
| BL-2576 | none | ~10 s | unmoved | docs |
| BL-2587 | none | ~25 s | unmoved | 0 of 175 (docs) |
| BL-2594 | short | ~4.5 min (est) | moved | 8 projects |
| BL-2578 | ~4 min (est) | ~130 s | moved | full suite, 87 |
| BL-2591 | ~3 min (est) | ~2 min (est) | moved | full suite, 87 |
| BL-2586 | unknown | ~225 s | moved | full, then 2 after a rejected push |
| BL-2590 | unknown | ~230 s (est) | moved | full, then 1 after a rejected push |
| BL-2592 | ~15 min (est) | ~164 s | moved | full suite, 87 |
| BL-2577 | ~14 min (est) | ~3.5 min (est) | moved | full, then 1 after a rejected push |
| BL-2579 | ~8 min (est) | ~4 min (est) | moved | 13 projects |
| BL-2588 | unknown | ~324 s | moved | 9 projects; two coordinator claim pushes landed during the hold |
| BL-2593 | unknown | up to ~10 min (est; counted as 600 s) | moved | long affected run |
| BL-2582 | long | ~791 s (22:58:33 to 23:11:44); an earlier hold from 22:48 aborted on a conflict | moved | 44 projects |
| BL-2583 | ~30 min (est) | ~12 min | moved | 14 projects; one abort on a coverage-table conflict |
| BL-2589 | long | ~452 s (00:23:39 to 00:31:11); an earlier hold of 23:25:33 to 23:33:20 was released unfinished at the stand-down | moved | 31 projects |
| BL-2581 | ~55 min (est) | ~526 s | moved | 10 projects; conflict resolved inside the lock |
| BL-2598 | ~40 min (est) | ~22 min (1320 s); the in-lock build alone took 9 min 23 s | moved | 47 projects |
| BL-2580 | long | ~366 s | moved | 21 projects |
| BL-2596 | ~26 min (23:46 to 00:12) | ~361 s | moved | 25 projects |
| BL-2585 | long | ~283 s; one 26 s abort | moved | 16 projects; three rebase conflicts on the coverage table |
| BL-2595 | unknown | ~207 s; one 16 s abort | moved | full suite, 87 |
| BL-2600 | unknown | ~245 s | moved | full suite, 87 |
| BL-2599 | long | ~135 s; one abort at 00:10 | moved | full suite, 87 |
| BL-2601 | unknown | ~295 s; one abort on an ADR conflict | moved | 20 projects |
| BL-2597 | unknown | ~181 s | moved | 17 projects |

### Median and p90

Nearest-rank percentiles, in seconds; estimates are included, unknowns are not.

| Figure | n | Median | p90 | Worst |
|---|---|---|---|---|
| Hold, all landings | 26 | about 243 s (4.0 min) | 720 s (12 min) | 1320 s (22 min) |
| Hold, moved path only | 23 | 270 s (4.5 min) | 720 s (12 min) | 1320 s |
| Hold, unmoved path | 3 | 25 s | 46 s | 46 s |
| Wait, all landings with a figure | 13 | about 480 s (8 min) | about 2400 s (40 min) | about 3300 s (55 min) |
| Wait, moved path only | 10 | about 870 s (14.5 min) | about 2400 s | about 3300 s |

The ADR estimated 0.5 to 2.5 minutes for a hold. The unmoved path met it (10 to 46 s) but only three of 26 landings
took it. The moved path, 23 of 26, held a median of 4.5 minutes and a p90 of 12 minutes: above the 0.5 to 2.5 minute estimate, and about the 4 to 5
minutes of the old whole-suite hold at the median. Holds summed to about 8480 s, so the lock
was busy about two thirds of the roughly 3.5 hours. Landings ran at about 7 an hour against a plan ceiling of about 15.

### The three biggest causes

1. **The moved path does a build and tests inside the lock, on a machine the other lanes are loading.** The hold is
   almost entirely the moved path: median 270 s against 25 s unmoved. How long it takes depends on the machine, not the
   change: BL-2598's incremental build alone took 9 min 23 s with seven lanes building, while full-suite holds with
   fewer lanes running were 2 to 4 minutes. Only 3 of 26 landings found origin unmoved, because with many lanes landing
   every few minutes a verify that takes longer than the gap is always stale. The full suite was not the cause: six
   holds ran it (87 projects) and took 120 to 245 s, shorter than the 44-project (791 s) and 47-project (1320 s) runs.
2. **Waiters have no order, so some starve.** Retrying every 20 seconds gave no ordering. BL-2581 waited about an hour,
   BL-2598 about 40 minutes and BL-2583 about 30 while lanes that asked later went first, until the coordinator asked
   the other lanes to stand down at about 23:33. The stand-down released BL-2589's hold unfinished (23:25:33 to
   23:33:20), which redid its whole integration later. Median moved-path wait was 14.5 minutes against a median moved
   hold of 4.5.
3. **Shared hot files made rebases conflict, and each conflict threw away a wait.** At least 7 lanes aborted a hold on
   a conflict or the stand-down (BL-2582, 2583, 2585, 2589, 2595, 2599, 2601), three more landed after a rejected push
   (BL-2586, 2590, 2577), and BL-2585 had three coverage-table conflicts. The files were
   `PeerDisclosureCoverageTests.cs`, the `KnownHits` table in `PeerDisclosureSourceScanTests.cs` and ADR-0207,
   each edited by seven lanes of the NFR-019 family whose `touches` named different projects, so the board's overlap
   rule did not keep them apart. A lesser cause: coordinator claim pushes made without the lock moved origin under
   holders twice (BL-2588, BL-2593); the coordinator has taken the lock for its own pushes since about 22:47.

### Decision

Decided by Claude under Stewart's delegation. The two-step shape of the ADR (verify outside, confirm inside; unmoved
path pushes at once; moved path rebases, builds, runs the affected tests) **stays**: the unmoved path worked, the
affected-set step did its job, and no break reached `factory/phase-1` from it. What the numbers show is a queueing
problem (cause 2), a planning problem (cause 3) and an overload problem (cause 1), not a flaw in what is done inside
the lock. Three changes, each filed as one task:

- **BL-2604 - first-come-first-served tickets.** A lane takes a ticket in `integrate.queue` and acquires the lock
  only when its ticket is the oldest. The acquire snippet is unchanged. This also updates the "Integration steps" block
  of `.claude/commands/task-run.md`, so the block is not changed in this task.
- **BL-2605 - name shared tables in touches.** The planner names every table, registry or ADR several tasks add to by
  exact path, so the board's overlap rule keeps those lanes apart.
- **BL-2606 - throttle new lanes.** The coordinator starts no new lane while 3 or more wait for the lock, and takes the
  lock for its own pushes. The 9-lane cap is Stewart's and is unchanged.

Considered and rejected:

- **Cap the moved path's in-lock work to the lane's own projects** (rebase and rerun only when the rebase touches
  them). It would shorten holds, but it drops exactly the check against newcomers' changes that Decision 3 keeps, and the
  remaining-risk section above counts on it. Wait, not the content of the hold, was the larger cost (median moved wait 14.5 min
  against hold 4.5 min), so the first three changes are tried first.
- **Fewer lanes only.** Without an order, a smaller crowd still starves the unlucky; BL-2606 applies it only while the
  queue is long.

Measure again after BL-2604 to BL-2606 land: the next 10 integrations should show a moved-path wait p90 under 15 minutes
and no wait over 30. If they do not, reopen the in-lock cap above with that data.

## Amendment 2 (2026-12-11): the ticket queue in front of the lock (BL-2604)

Decided by Claude under Stewart's delegation. Amendment 1 chose first-come-first-served tickets; this is how they work.

- **Ticket.** A directory `Z:\repos\Surl.lanes\integrate.queue\<yyyyMMddHHmmssfff UTC>-<task id>`, made by `.claude/skills/task-board/integrate-queue.ps1 take`. Creating a directory without `-Force` is atomic on Windows, so two lanes never share one (a clash in the same millisecond moves the stamp on by one). Names sort ordinally, so the first name is the oldest.
- **Turn.** `turn` answers YES only when the ticket is first. The lane then runs the unchanged lock acquire and removes its ticket at once; a lane that gives up or aborts removes it too. Waiting stays a foreground `Start-Sleep 20` and a new `turn`; no loop, job or timer.
- **Stale rule.** Each `turn` refreshes the ticket's LastWriteTime as a heartbeat. A ticket silent for more than 300 seconds (15 missed polls) belonged to a crashed or cancelled lane; `turn` and `sweep` remove it, and a lane told GONE takes a new ticket (it loses its place, which is the price of a lost heartbeat). The lock holder has already removed its ticket, so a long hold never makes one stale.
- **Tests.** `integrate-queue.ps1 selftest` checks order, same-millisecond clashes, repeat takes, stale removal and removal, in a temporary folder (the repository has no other PowerShell test pattern, so the script carries its own).


## Amendment 3 (2026-12-11): no new lane while 3 or more lanes wait (BL-2606)

Decided by Claude under Stewart's delegation. Amendment 1 measured the lock busy about two thirds of a batch with 9 lanes running; the 9-lane and 64 GB caps stay as Stewart set them, and this is a coordinator rule below them.

- **Rule.** The coordinator starts a new lane only while fewer than 3 lanes wait for the integrate lock. Three or more waiters mean the lock, not the lanes, is the bottleneck, so another lane only lengthens the queue and slows every in-lock build.
- **Counting.** Waiters are the tickets `.claude\skills\task-board\integrate-queue.ps1 list` prints (Amendment 2), less the holder's own, who has already removed its ticket. A ticket of the coordinator's own counts like any other.
- **Coordinator's own pushes.** Since 2026-12-10 22:47 the coordinator takes a queue ticket and the lock, with the same steps, for each of its own pushes to `factory/phase-1` (claims, moves, merges), so it queues behind lanes instead of racing them.
- **Unchanged.** At most 9 subagents, everything under 64 GB, and `task-board.ps1 capacity`.

## Amendment 4 (2026-12-23): the script finds the lanes folder and takes and releases the lock (BL-2975)

Decided by Claude under Stewart's delegation. [ADR-0231](ADR-0231-the-repository-holds-everything-needed-to-work-on-surl.md)
decision 3 allows no fixed machine path; this replaces the `New-Item` snippet of Decision 2 and the path of Amendment 2.

- **Folder.** `integrate-queue.ps1` puts the queue and the lock in `<main checkout>.lanes`, the main checkout being the
  parent of `git rev-parse --git-common-dir` for the repository the script is in, so every worktree agrees. It asks with
  `GIT_DIR`, `GIT_WORK_TREE` and `GIT_COMMON_DIR` removed. `-QueueRoot` overrides it. No brief or document names a path.
- **Acquire.** `acquire -TaskId <id>` writes `holder.txt` into a new folder and renames that folder to `integrate.lock`.
  The rename fails when the lock exists, so it is as exclusive as the old `New-Item` without `-Force`, and a lock never
  appears without its holder. `ACQUIRED` (exit 0) is the acquire, and only then are the task's tickets removed; `REFUSED`
  (exit 3) keeps them. A holder that asks again is told it holds the lock, so it never waits for itself.
- **Holder.** The task id; the coordinator uses `coordinator`. `release -TaskId <id>` removes the lock only when
  `holder.txt` names that id.
- **Locks made by hand.** A lane that started before this change still runs `New-Item` and `Remove-Item` on the same
  path, and each way fails on the other's lock. The script never takes or removes a lock without `holder.txt`.
- **No stale rule for the lock.** A lock left by a dead subagent is cleared by the coordinator once it knows the holder
  has stopped ([Running the Surl repository](../../Wiki/Running-The-Repository.md)).
- **Tests.** `selftest` adds a temporary main checkout and worktree, in a path with a space.
