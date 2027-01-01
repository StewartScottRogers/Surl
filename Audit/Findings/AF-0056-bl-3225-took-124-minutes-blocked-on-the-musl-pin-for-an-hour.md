---
id: AF-0056
title: BL-3225 took 124 minutes: blocked on the musl pin for an hour, then a CI wait
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3225:musl-pin-and-ci-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0056 - BL-3225 took 124 minutes: blocked on the musl pin for an hour, then a CI wait

## Summary

The process auditor reported this at severity Low: BL-3225 took 124 minutes: blocked on the musl pin for an hour, then a CI wait

## Evidence

Location: `Tasks/Done/BL-3225-close-gf-0013-the-linux-x64-libtests-binary-is-built-without.md`

Claimed 09:38 on 2026-12-31, blocked 09:49 until reclaimed 10:53, then waited for CI run 53013578159 (36 minutes). Done 11:42.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3225-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 149b8230d 2026-12-31T09:38:34-07:00; done 487e687b0 2026-12-31T11:42:40-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
