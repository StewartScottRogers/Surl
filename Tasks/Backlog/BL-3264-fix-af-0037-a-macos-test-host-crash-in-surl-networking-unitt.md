---
id: BL-3264
title: Fix AF-0037: A macOS test host crash in Surl.Networking.UnitTests on master was never filed
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/ci.yml]
requirement: none
created: 2027-01-01
completed:
---
# BL-3264 — Fix AF-0037: A macOS test host crash in Surl.Networking.UnitTests on master was never filed

## Goal

The defect the audit office reported as AF-0037 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0037 (Low, process auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0037-a-macos-test-host-crash-in-surl-networking-unittests-on-mast.md` on the `audit` branch.

Location: `.github/workflows/ci.yml`

Run 51776144466 (master, 2e9d1d469, ended 2026-12-25T12:02:15Z): 'The active test run was aborted. Reason: Test host process crashed' on macos-latest, reported beside Surl.Networking.UnitTests. No task file names the run or the crash, and the next green run was 2026-12-26T21:07Z.

Reproduction, from the finding:

Run from the repository root:

```powershell
gh run view 51776144466 --log-failed | Select-String 'test run was aborted'; git log --format='%h %cI %s' -S 'Test host process crashed' HEAD -- Tasks
```

- Expected: The crash is followed by a task that names it.
- Actual: The log shows 'Test host process crashed'; git log prints nothing.

The finding closes only when a later re-audit by the process auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [ ] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
