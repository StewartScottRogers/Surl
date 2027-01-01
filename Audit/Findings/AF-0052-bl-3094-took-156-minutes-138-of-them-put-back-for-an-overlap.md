---
id: AF-0052
title: BL-3094 took 156 minutes, 138 of them put back for an overlap
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3094:overlap-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0052 - BL-3094 took 156 minutes, 138 of them put back for an overlap

## Summary

The process auditor reported this at severity Low: BL-3094 took 156 minutes, 138 of them put back for an overlap

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3094-end-a-fault-rule-s-delay-on-an-http-server-http-2-stream-whe.md`

Claimed 12:15:36 on 2026-12-30 and put back 24 seconds later because it overlapped BL-3087 in the HTTP library; claimed again 14:34 and done 14:52.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3094-*'
```

- Expected: Done within 120 minutes of the first claim.
- Actual: 3d45172f0 12:15:36 claim; 6e0ab2c86 12:16:00 put back; c4ccd8e63 14:34:05 claim; 95ecb0b2d 14:52:02 done.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
