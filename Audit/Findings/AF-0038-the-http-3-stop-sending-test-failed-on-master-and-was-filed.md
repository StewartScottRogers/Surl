---
id: AF-0038
title: The HTTP/3 STOP_SENDING test failed on master and was filed only when it failed again five days later
auditor: process
severity: Low
status: rejected
reason: Fixed by BL-3230. Surly Cookbook Author approved on 2027-01-01.
key: process:ci:http3-stop-sending-unfiled-ci-red
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0038 - The HTTP/3 STOP_SENDING test failed on master and was filed only when it failed again five days later

## Summary

The process auditor reported this at severity Low: The HTTP/3 STOP_SENDING test failed on master and was filed only when it failed again five days later

## Evidence

Location: `.github/workflows/ci.yml`

Run 52028856173 (master, e8c3fc956, ended 2026-12-27T00:26:30Z) failed Http3_SendAfterTheClientsStopSending_IsNotTakenWholeAndTheSendingTaskDoesNotFault on ubuntu-latest. The first task naming the test is BL-3230 (2026-12-31T... 2027-01-01T08:00Z), filed after run 53092399950 failed the same test on master.

## Reproduction

Run from the repository root:

```powershell
gh run view 52028856173 --json conclusion,headBranch,updatedAt; git log --reverse --format='%h %cI %s' -S 'Http3_SendAfterTheClientsStopSending' HEAD -- Tasks
```

- Expected: A task naming the failure within 30 minutes of 2026-12-27T00:26:30Z.
- Actual: First task commit 2d98c3771 at 2027-01-01T01:00:43-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Fixed by BL-3230. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Fixed by BL-3230. Surly Cookbook Author approved on 2027-01-01.
