---
id: AF-0043
title: BL-3183 took 444 minutes: an overlap delay, then CI and release run waits
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3183:overlap-and-run-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0043 - BL-3183 took 444 minutes: an overlap delay, then CI and release run waits

## Summary

The process auditor reported this at severity Low: BL-3183 took 444 minutes: an overlap delay, then CI and release run waits

## Evidence

Location: `Tasks/Done/BL-3183-close-gf-0009-upstream-test-cases-are-skipped-as-strippart-u.md`

First claimed 21:06 on 2026-12-30 and put back for BL-3194; reclaimed 00:08; parked 00:40 for a CI run (52938475663, which itself failed on Windows), then needed release run 52947345088 for three rows. Done 04:30.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3183-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 4b7f4b63f 2026-12-30T21:06:15-07:00; done 466ece079 2026-12-31T04:30:15-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
