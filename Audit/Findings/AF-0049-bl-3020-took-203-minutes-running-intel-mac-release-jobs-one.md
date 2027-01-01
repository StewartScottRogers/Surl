---
id: AF-0049
title: BL-3020 took 203 minutes running Intel Mac release jobs one after another
auditor: process
severity: Low
status: rejected
reason: Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
key: process:BL-3020:release-run-wait-slow-task
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0049 - BL-3020 took 203 minutes running Intel Mac release jobs one after another

## Summary

The process auditor reported this at severity Low: BL-3020 took 203 minutes running Intel Mac release jobs one after another

## Evidence

Location: `Tasks/Done/2026-12-31_0051/BL-3020-make-the-intel-mac-conformance-job-of-a-release-fit-well-ins.md`

Claimed 12:58 on 2026-12-26, done 16:22. Release runs 52001192615 (46 minutes), 52007675891 (68 minutes) and 52016721896 (64 minutes); the third was needed because the second uploaded no case results.

## Reproduction

Run from the repository root:

```powershell
git log --reverse --format='%h %cI %s' HEAD -- 'Tasks/*BL-3020-*'
```

- Expected: Done within 120 minutes of the claim.
- Actual: Claim fb121ed10 2026-12-26T12:58:48-07:00; done 813db0de0 2026-12-26T16:22:03-07:00.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. Waiting on CI or release runs; history with nothing to fix. Surly Cookbook Author approved on 2027-01-01.
