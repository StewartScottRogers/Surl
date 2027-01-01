---
id: AF-0030
title: Measure-IntegrationThroughput.ps1 help says the lock-time median uses the nearest rank; the code averages the two middle values
auditor: truthfulness
severity: Low
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Measure-IntegrationThroughput.ps1:lock-median-nearest-rank-false-help
task: BL-3262
tasks: BL-3262
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0030 - Measure-IntegrationThroughput.ps1 help says the lock-time median uses the nearest rank; the code averages the two middle values

## Summary

The truthfulness auditor reported this at severity Low: Measure-IntegrationThroughput.ps1 help says the lock-time median uses the nearest rank; the code averages the two middle values

## Evidence

Location: `Measure-IntegrationThroughput.ps1:25`

The help says of the lock hold times: 'Median and p90 use the nearest rank.' Only the p90 does (Get-Percentile). The median comes from Get-Median, which for an even number of samples returns the mean of the two middle values, a figure that need not be one of the samples.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Measure-IntegrationThroughput.ps1 -Pattern 'Median and p90|nearest rank|sorted\[\$middle - 1\]|Get-Median \$values' | ForEach-Object { $_.Line.Trim() }
```

- Expected: The median is taken at the nearest rank, or the help does not say so.
- Actual: The help says 'Median and p90 use the nearest rank.'; the code returns ([double]$sorted[$middle - 1] + [double]$sorted[$middle]) / 2, and the lock line prints Get-Median $values.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
