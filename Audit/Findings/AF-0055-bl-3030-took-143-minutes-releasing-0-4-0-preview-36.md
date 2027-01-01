---
id: AF-0055
title: BL-3030 took 143 minutes releasing 0.4.0-preview.36
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3030:release-run-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0055 - BL-3030 took 143 minutes releasing 0.4.0-preview.36

## Summary

The process auditor reported this at severity Low: BL-3030 took 143 minutes releasing 0.4.0-preview.36

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3030-release-0-4-0-preview-36.md`

Claimed 16:34 on 2026-12-26, tagged 17:37, done 18:57. The time is the merge's CI and dry run, then release run 52032447083, which passed first time: an unavoidable wait, not rework.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3030-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 5a2ee6527 2026-12-26T16:34:27-07:00; done b9ccca274 2026-12-26T18:57:55-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
