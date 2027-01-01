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
completed:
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

- [ ] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
