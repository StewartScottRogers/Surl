---
id: AF-0045
title: BL-3061 took 226 minutes: release 0.4.0-preview.37 needed a replacement pull request and a second release attempt
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3061:release-rework-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0045 - BL-3061 took 226 minutes: release 0.4.0-preview.37 needed a replacement pull request and a second release attempt

## Summary

The process auditor reported this at severity Low: BL-3061 took 226 minutes: release 0.4.0-preview.37 needed a replacement pull request and a second release attempt

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3061-release-0-4-0-preview-37.md`

Claimed 13:42 on 2026-12-27, done 17:28. The Notes say PR 276's trial release failed on a port test (BL-3062, filed 14:07, done 14:29), and release run 52184562434 passed only on its second attempt after a macOS DSA failure (BL-3063).

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3061-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 91da52b89 2026-12-27T13:42:57-07:00; done ecee6c30b 2026-12-27T17:28:58-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
