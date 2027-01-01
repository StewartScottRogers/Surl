---
id: AF-0050
title: BL-3185 took 188 minutes waiting for a CI run and then a release run
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3185:pass-rate-run-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0050 - BL-3185 took 188 minutes waiting for a CI run and then a release run

## Summary

The process auditor reported this at severity Low: BL-3185 took 188 minutes waiting for a CI run and then a release run

## Evidence

Location: `Tasks/Done/BL-3185-close-gf-0011-upstream-test-cases-are-skipped-as-unparsable.md`

Claimed 01:22 on 2026-12-31, parked 01:42 after 20 minutes of work; rows moved from CI run 52938475663 at 02:58 and from release run 52947345088. Done 04:30.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3185-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 071783f58 2026-12-31T01:22:03-07:00; done 466ece079 2026-12-31T04:30:15-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
