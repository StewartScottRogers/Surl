---
id: AF-0046
title: BL-3194 took 224 minutes, nearly all waiting for a CI run to be dispatched
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3194:ci-run-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0046 - BL-3194 took 224 minutes, nearly all waiting for a CI run to be dispatched

## Summary

The process auditor reported this at severity Low: BL-3194 took 224 minutes, nearly all waiting for a CI run to be dispatched

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3194-pass-upstream-s-aws-sigv4-cases-439-and-3222-with-the-debug.md`

Claimed 21:07 on 2026-12-30 and parked 21:18 with the fix landed. The run that proved it, 52921290418, was created 07:10Z (00:10 local) after run 52915085151 failed on the SFTP chown tests. Done 00:51.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3194-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim 686bd5d27 2026-12-30T21:07:31-07:00; parked 62fa68e51 21:18:42; done 359155684 2026-12-31T00:47:31-07:00 (moved to Done by 00:51).

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
