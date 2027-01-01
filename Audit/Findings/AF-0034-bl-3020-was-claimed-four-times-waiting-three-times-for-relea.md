---
id: AF-0034
title: BL-3020 was claimed four times, waiting three times for release runs
auditor: process
severity: Low
status: rejected
reason: Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3020:ci-wait-redone-work
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0034 - BL-3020 was claimed four times, waiting three times for release runs

## Summary

The process auditor reported this at severity Low: BL-3020 was claimed four times, waiting three times for release runs

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3020-make-the-intel-mac-conformance-job-of-a-release-fit-well-ins.md`

Four claims on 2026-12-26, separated by waits for runs 52001192615 and 52007675891 and for the next merge pull request's dry run. The third wait existed because run 52007675891 uploaded no case results (the upload step looked in the wrong folder and only warned), as the task's Notes record, so that check was run again.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path 'Tasks/Done/2026-12-31_0051/BL-3020-*.md' -Pattern '-> (Doing|Backlog|Blocked)'
```

- Expected: Fewer than 3 claims.
- Actual: 4 arrivals in Doing, 3 waits.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
