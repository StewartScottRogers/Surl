---
id: AF-0032
title: BL-3183 was claimed three times: started into an overlap with BL-3194, then parked for CI
auditor: process
severity: Low
status: rejected
reason: Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3183:overlap-and-ci-wait-redone-work
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0032 - BL-3183 was claimed three times: started into an overlap with BL-3194, then parked for CI

## Summary

The process auditor reported this at severity Low: BL-3183 was claimed three times: started into an overlap with BL-3194, then parked for CI

## Evidence

Location: `Tasks/Done/BL-3183-close-gf-0009-upstream-test-cases-are-skipped-as-strippart-u.md`

Claimed 21:06 on 2026-12-30 (4b7f4b63f) and put back two minutes later (f98a82a32) because BL-3194 held the same files. Claimed again 00:08, parked 00:40 for a ci.yml run, and claimed a third time. The second return is a CI wait not worded 'Waiting for run:', so the measure counts it. No code was discarded.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path 'Tasks/Done/BL-3183-*.md' -Pattern '-> (Doing|Backlog|Blocked)'
```

- Expected: Fewer than 3 claims and fewer than 2 returns.
- Actual: Doing; Backlog (share files with BL-3194); Doing; Blocked (waiting for a ci.yml run); Doing.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
