---
id: BL-3263
title: Fix AF-0035: Pull request 261 was merged to master before its CI ended, CI then failed on macOS, and no task was filed for 91 minutes
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/ci.yml]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3263 — Fix AF-0035: Pull request 261 was merged to master before its CI ended, CI then failed on macOS, and no task was filed for 91 minutes

## Goal

The defect the audit office reported as AF-0035 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0035 (High, process auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0035-pull-request-261-was-merged-to-master-before-its-ci-ended-ci.md` on the `audit` branch.

Location: `.github/workflows/ci.yml`

Run 51714581058 (factory/merge-20261224-200717, 595e30995) failed Build and test (macos-latest) on DisposeAsync_TheUnfinishedSecuredReadFailsOnAMalformedRecord_StillDiscardsUnderTls, ending 2026-12-25T03:31:08Z. PR 261 had been merged at 03:18:46Z. BL-3014 was filed at 05:02:28Z; the first green run was 07:11Z. PRs 260 and 262 to 265 were also merged with no successful CI run on their head; 263 carried the same failure, was tagged v0.4.0-preview.34, and the release run failed on it (BL-3013), so preview.34 was never published. Documentation/Wiki/Running-The-Repository.md records macOS checks as optional on master, while CLAUDE.md requires all three systems.

Reproduction, from the finding:

Run from the repository root:

```powershell
gh pr view 261 --json mergedAt,headRefOid; gh run view 51714581058 --json conclusion,headBranch,updatedAt; git log --reverse --format='%h %cI %s' -S 'TheUnfinishedSecuredReadFails' HEAD -- Tasks
```

- Expected: CI succeeds before the merge, or the failure has a task within 30 minutes of the run ending.
- Actual: Merged 03:18:46Z; conclusion failure at 03:31:08Z; first task 634ca3362 at 2026-12-24T22:02:28-07:00 (05:02:28Z).

The finding closes only when a later re-audit by the process auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] Both macOS jobs are required checks on `master`, read back from branch protection. This replaces the box asking for the finding's reproduction to change, which reads fixed history (approved by the Surly Cookbook Author, 2027-01-01).
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- What happened: pull request 261 was opened 2026-12-25T03:08:14Z and merged 03:18:46Z, 27 seconds after the last of the
  four required checks passed and 11 seconds after `Build and test (macos-latest)` started. Branch protection allowed it:
  the macOS jobs are not required on `master` (Stewart, 2026-12-23). The rule in `CLAUDE.md` did not.
- Today: protection is unchanged (same four checks, admins included, auto-merge off, no rulesets), so nothing mechanical
  stops a repeat. Of the merges in the last 60, #260 to #265 and most before them went in without a successful run;
  since #269 only #288 was merged before its run ended (macOS waiting for a runner, passed on rerun), and #289 to #309
  were all merged after success.
- Done here: `Documentation/Wiki/Running-The-Repository.md`, "Merging to `master`", now says the protection is not the
  rule, how to check the whole run, never `--auto`, and to file a task for a red run within 30 minutes. `ci.yml` is
  unchanged: no edit to it blocks a merge without a protection change.
- The first box cannot be ticked: the reproduction reads fixed history (PR 261's merge time, that run, the first task),
  so it gives the recorded result whatever is changed. A re-audit has to judge later merges.
- Mechanical prevention needs a repository setting and Stewart's new yes: add `Build and test (macos-latest)` and
  `Upstream test cases (macos-latest)` to the required status checks of `master`.
- Seen, not changed: `RunDarkFactory.ps1 -MergeToMaster` merges only after a successful run, but writes the pull request
  body into `<checkout>.logs` before anything creates that folder.

- 2027-01-01, closed: Stewart approved "yes, make the Surl macOS jobs required"; both macOS jobs are now required checks on `master`. The first box stays unticked, since the reproduction reads fixed history. Surly Cookbook Author approved closing on the written rule.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Blocked. Stewart: the merge rule is now in the wiki, but only required macOS checks on master stop a repeat (needs his yes, a repository setting); the reproduction reads fixed history, so box 1 cannot be ticked
- 2027-01-01: Blocked -> Doing.
- 2027-01-01: Doing -> Done. macOS jobs made required on master (Stewart, 2027-01-01); merge rule written. A re-audit judges later merges.
