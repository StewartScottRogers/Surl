---
id: AF-0054
title: BL-3177 took 147 minutes: a lane's permission refusal left work to the coordinator, and a CI wait
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3177:permission-refusal-and-ci-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0054 - BL-3177 took 147 minutes: a lane's permission refusal left work to the coordinator, and a CI wait

## Summary

The process auditor reported this at severity Low: BL-3177 took 147 minutes: a lane's permission refusal left work to the coordinator, and a CI wait

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3177-close-gf-0003-upstream-test-cases-are-skipped-as-feature-mis.md`

Claimed 18:00 on 2026-12-30, blocked 18:34: the permission system refused the lane's copy of the passing list, and the linux-x64 row needed a CI run. The coordinator reclaimed at 20:06. Done 20:27.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3177-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 45582e00d 2026-12-30T18:00:00-07:00; done 17c1b5e0a 2026-12-30T20:27:27-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
