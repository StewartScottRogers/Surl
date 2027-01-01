---
id: AF-0040
title: BL-3015 took 907 minutes, mostly two Intel Mac measuring runs
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3015:intel-mac-measure-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0040 - BL-3015 took 907 minutes, mostly two Intel Mac measuring runs

## Summary

The process auditor reported this at severity Low: BL-3015 took 907 minutes, mostly two Intel Mac measuring runs

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3015-make-the-intel-mac-fast-tests-of-a-release-fit-well-inside-t.md`

Claimed 2026-12-25T21:49, done 2026-12-26T12:57 (median 24 minutes). It parked twice for release runs 51906559773 (06:02Z to 06:53Z) and 51965871291 (15:08Z to 15:29Z), with hours between the first run ending and the second starting.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3015-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim dc3d64b1d 2026-12-25T21:49:59-07:00; done ad6902e2b 2026-12-26T12:57:24-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
