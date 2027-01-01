---
id: AF-0057
title: BL-3064 took 123 minutes, 93 of them waiting for a CI run
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3064:ci-run-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0057 - BL-3064 took 123 minutes, 93 of them waiting for a CI run

## Summary

The process auditor reported this at severity Low: BL-3064 took 123 minutes, 93 of them waiting for a CI run

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3064-fail-a-test-when-a-document-links-to-a-missing-file-misses-a.md`

Claimed 05:52 on 2026-12-28, parked 06:21 for CI run 52303743353 (13:21Z to 15:01Z, two attempts). Done 07:55.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3064-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 7cada0c7d 2026-12-28T05:52:07-07:00; done 420d3528c 2026-12-28T07:55:00-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
