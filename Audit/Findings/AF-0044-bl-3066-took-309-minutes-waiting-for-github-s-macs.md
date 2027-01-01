---
id: AF-0044
title: BL-3066 took 309 minutes waiting for GitHub's Macs
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3066:mac-runner-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0044 - BL-3066 took 309 minutes waiting for GitHub's Macs

## Summary

The process auditor reported this at severity Low: BL-3066 took 309 minutes waiting for GitHub's Macs

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3066-move-the-workflows-off-actions-that-need-node-js-20.md`

Claimed 05:52 on 2026-12-28, done 11:00. The Log says it was left in Doing 'waiting for GitHub Macs'; CI run 52300482138 reached attempt 7 and ended at 17:56Z.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3066-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 7cada0c7d 2026-12-28T05:52:07-07:00; done 8f52a45f5 2026-12-28T11:00:43-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
