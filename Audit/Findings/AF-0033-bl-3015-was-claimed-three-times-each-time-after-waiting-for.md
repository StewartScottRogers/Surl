---
id: AF-0033
title: BL-3015 was claimed three times, each time after waiting for a measuring release run
auditor: process
severity: Low
status: rejected
reason: Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3015:ci-wait-redone-work
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0033 - BL-3015 was claimed three times, each time after waiting for a measuring release run

## Summary

The process auditor reported this at severity Low: BL-3015 was claimed three times, each time after waiting for a measuring release run

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3015-make-the-intel-mac-fast-tests-of-a-release-fit-well-inside-t.md`

Three claims on 2026-12-25 and 26, separated by 'Waiting for run:51906559773' and 'Waiting for run:51965871291'. Both waits measured or verified on an Intel Mac; no work was redone. Reported because the rule counts claims.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path 'Tasks/Done/2026-12-31_0051/BL-3015-*.md' -Pattern '-> (Doing|Backlog|Blocked)'
```

- Expected: Fewer than 3 claims.
- Actual: 3 arrivals in Doing, 2 CI waits.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
