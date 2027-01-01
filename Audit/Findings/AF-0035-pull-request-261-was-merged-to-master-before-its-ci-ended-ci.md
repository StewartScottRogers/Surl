---
id: AF-0035
title: Pull request 261 was merged to master before its CI ended, CI then failed on macOS, and no task was filed for 91 minutes
auditor: process
severity: High
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: process:ci:tls-close-test-merge-ci-red
task: BL-3263
tasks: BL-3263
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0035 - Pull request 261 was merged to master before its CI ended, CI then failed on macOS, and no task was filed for 91 minutes

## Summary

The process auditor reported this at severity High: Pull request 261 was merged to master before its CI ended, CI then failed on macOS, and no task was filed for 91 minutes

## Evidence

Location: `.github/workflows/ci.yml`

Run 51714581058 (factory/merge-20261224-200717, 595e30995) failed Build and test (macos-latest) on DisposeAsync_TheUnfinishedSecuredReadFailsOnAMalformedRecord_StillDiscardsUnderTls, ending 2026-12-25T03:31:08Z. PR 261 had been merged at 03:18:46Z. BL-3014 was filed at 05:02:28Z; the first green run was 07:11Z. PRs 260 and 262 to 265 were also merged with no successful CI run on their head; 263 carried the same failure, was tagged v0.4.0-preview.34, and the release run failed on it (BL-3013), so preview.34 was never published. Documentation/Wiki/Running-The-Repository.md records macOS checks as optional on master, while CLAUDE.md requires all three systems.

## Reproduction

Run from the repository root:

```powershell
gh pr view 261 --json mergedAt,headRefOid; gh run view 51714581058 --json conclusion,headBranch,updatedAt; git log --reverse --format='%h %cI %s' -S 'TheUnfinishedSecuredReadFails' HEAD -- Tasks
```

- Expected: CI succeeds before the merge, or the failure has a task within 30 minutes of the run ending.
- Actual: Merged 03:18:46Z; conclusion failure at 03:31:08Z; first task 634ca3362 at 2026-12-24T22:02:28-07:00 (05:02:28Z).

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
