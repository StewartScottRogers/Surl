---
id: AF-0041
title: BL-3016 took 900 minutes, its finished fix waiting for the coordinator to send a message
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3016:coordinator-message-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0041 - BL-3016 took 900 minutes, its finished fix waiting for the coordinator to send a message

## Summary

The process auditor reported this at severity Low: BL-3016 took 900 minutes, its finished fix waiting for the coordinator to send a message

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3016-end-the-message-watch-when-nothing-reads-its-output-any-more.md`

Claimed 2026-12-25T21:49; the fix f97e75c6a was committed 22:55. The Log says it 'stays in Doing until the coordinator has sent the message'. Notes landed 08:25 and Done 12:50 on 12-26.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3016-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim dc3d64b1d 2026-12-25T21:49:59-07:00; done df93d11e1 2026-12-26T12:50:06-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
