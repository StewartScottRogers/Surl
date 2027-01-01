---
id: BL-3262
title: Fix AF-0030: Measure-IntegrationThroughput.ps1 help says the lock-time median uses the nearest rank; the code averages the two middle values
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Measure-IntegrationThroughput.ps1]
requirement: none
created: 2027-01-01
completed:
---
# BL-3262 — Fix AF-0030: Measure-IntegrationThroughput.ps1 help says the lock-time median uses the nearest rank; the code averages the two middle values

## Goal

The defect the audit office reported as AF-0030 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0030 (Low, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0030-measure-integrationthroughput-ps1-help-says-the-lock-time-me.md` on the `audit` branch.

Location: `Measure-IntegrationThroughput.ps1:25`

The help says of the lock hold times: 'Median and p90 use the nearest rank.' Only the p90 does (Get-Percentile). The median comes from Get-Median, which for an even number of samples returns the mean of the two middle values, a figure that need not be one of the samples.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path Measure-IntegrationThroughput.ps1 -Pattern 'Median and p90|nearest rank|sorted\[\$middle - 1\]|Get-Median \$values' | ForEach-Object { $_.Line.Trim() }
```

- Expected: The median is taken at the nearest rank, or the help does not say so.
- Actual: The help says 'Median and p90 use the nearest rank.'; the code returns ([double]$sorted[$middle - 1] + [double]$sorted[$middle]) / 2, and the lock line prints Get-Median $values.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [ ] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
