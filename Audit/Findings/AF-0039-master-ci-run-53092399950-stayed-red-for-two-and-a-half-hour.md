---
id: AF-0039
title: Master CI run 53092399950 stayed red for two and a half hours before a task named it
auditor: process
severity: Low
status: rejected
reason: Fixed by BL-3230. Surly Cookbook Author approved on 2027-01-01.
key: process:ci:http3-stop-sending-late-filing-ci-red
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0039 - Master CI run 53092399950 stayed red for two and a half hours before a task named it

## Summary

The process auditor reported this at severity Low: Master CI run 53092399950 stayed red for two and a half hours before a task named it

## Evidence

Location: `.github/workflows/ci.yml`

Run 53092399950 (master, 41c6be2e6) failed on ubuntu-latest, ending 2027-01-01T05:31:43Z. BL-3230 was claimed at 08:00:43Z (149 minutes later), fixed at 08:32Z (b2f726116), and the next green run ended 09:18Z.

## Reproduction

Run from the repository root:

```powershell
gh run view 53092399950 --json conclusion,headBranch,updatedAt; git log --reverse --format='%h %cI %s' -S '53092399950' HEAD -- Tasks
```

- Expected: A task naming the run within 30 minutes of 05:31:43Z.
- Actual: failure at 05:31:43Z; first naming commit 2d98c3771 at 2027-01-01T01:00:43-07:00 (08:00:43Z).

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Fixed by BL-3230. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Fixed by BL-3230. Surly Cookbook Author approved on 2027-01-01.
