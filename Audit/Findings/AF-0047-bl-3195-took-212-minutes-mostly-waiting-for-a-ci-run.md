---
id: AF-0047
title: BL-3195 took 212 minutes, mostly waiting for a CI run
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3195:ci-run-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0047 - BL-3195 took 212 minutes, mostly waiting for a CI run

## Summary

The process auditor reported this at severity Low: BL-3195 took 212 minutes, mostly waiting for a CI run

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3195-record-the-proxy-disconnect-line-upstream-cases-503-and-1509.md`

Claimed 21:19 on 2026-12-30, parked 21:54 with the fix landed, proved by CI run 52921290418 (07:10Z to 07:24Z). Done 00:51.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3195-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 57ca98129 2026-12-30T21:19:42-07:00; done 2026-12-31T00:51:31-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
