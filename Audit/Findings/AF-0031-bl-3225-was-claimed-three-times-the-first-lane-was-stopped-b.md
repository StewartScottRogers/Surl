---
id: AF-0031
title: BL-3225 was claimed three times: the first lane was stopped by a stale Alpine musl pin it was not allowed to move
auditor: process
severity: Medium
status: rejected
reason: Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3225:musl-pin-block-redone-work
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0031 - BL-3225 was claimed three times: the first lane was stopped by a stale Alpine musl pin it was not allowed to move

## Summary

The process auditor reported this at severity Medium: BL-3225 was claimed three times: the first lane was stopped by a stale Alpine musl pin it was not allowed to move

## Evidence

Location: `Tasks/Done/BL-3225-close-gf-0013-the-linux-x64-libtests-binary-is-built-without.md`

First lane claimed 09:38 on 2026-12-31 and blocked at 09:49: Alpine no longer served musl 1.2.5-r13 and the brief allowed no download of r14. It changed only the task file. A second lane claimed at 10:53 after BL-3226 re-pinned musl, then parked for CI run 53013578159 and was claimed a third time; done 11:42.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path 'Tasks/Done/BL-3225-*.md' -Pattern '-> (Doing|Backlog|Blocked)'
```

- Expected: One claim, plus at most re-claims after a CI wait.
- Actual: Doing; Blocked (musl 1.2.5-r13 no longer served); Doing; Blocked (Waiting for run:53013578159); Doing.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Claimed again for CI waits or a one-off pin; no work was lost. Surly Cookbook Author approved on 2027-01-01.
