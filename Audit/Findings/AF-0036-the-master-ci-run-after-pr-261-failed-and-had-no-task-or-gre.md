---
id: AF-0036
title: The master CI run after PR 261 failed and had no task or green run for 90 minutes
auditor: process
severity: Low
status: rejected
reason: Same incident as AF-0035. Surly Cookbook Author approved on 2027-01-01.
key: process:ci:tls-close-test-master-ci-red
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0036 - The master CI run after PR 261 failed and had no task or green run for 90 minutes

## Summary

The process auditor reported this at severity Low: The master CI run after PR 261 failed and had no task or green run for 90 minutes

## Evidence

Location: `.github/workflows/ci.yml`

Run 51715932069 (master, 9b9b2e919) failed Fast tests on macos-latest (Surl.Networking.UnitTests, 1 failed), ending 2026-12-25T03:32:19Z. BL-3014 was filed at 05:02:28Z, 90 minutes later. The fix was verified in run 51736180591 (07:11Z).

## Reproduction

Run from the repository root:

```powershell
gh run view 51715932069 --json conclusion,headBranch,updatedAt; git log --reverse --format='%h %cI %s' -S 'TheUnfinishedSecuredReadFails' HEAD -- Tasks
```

- Expected: A task naming the failure within 30 minutes of 03:32:19Z.
- Actual: failure on master at 03:32:19Z; first task at 05:02:28Z.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Same incident as AF-0035. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Same incident as AF-0035. Surly Cookbook Author approved on 2027-01-01.
