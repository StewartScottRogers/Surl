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
