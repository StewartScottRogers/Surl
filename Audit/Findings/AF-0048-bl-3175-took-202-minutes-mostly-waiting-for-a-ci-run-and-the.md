---
id: AF-0048
title: BL-3175 took 202 minutes, mostly waiting for a CI run and the coordinator's follow-up
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3175:ci-run-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0048 - BL-3175 took 202 minutes, mostly waiting for a CI run and the coordinator's follow-up

## Summary

The process auditor reported this at severity Low: BL-3175 took 202 minutes, mostly waiting for a CI run and the coordinator's follow-up

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3175-close-gf-0001-upstream-test-cases-are-skipped-as-debug-build.md`

Claimed 17:05 on 2026-12-30, blocked 17:33 on CI run 52871350064 (ended 01:20Z, 18:20 local). The pass-rate row moved only at 20:17, from the later run 52884560699. Done 20:27.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3175-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 7956d5a64 2026-12-30T17:05:34-07:00; done 17c1b5e0a 2026-12-30T20:27:27-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
