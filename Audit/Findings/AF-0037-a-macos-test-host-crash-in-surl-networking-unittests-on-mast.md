---
id: AF-0037
title: A macOS test host crash in Surl.Networking.UnitTests on master was never filed
auditor: process
severity: Low
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: process:ci:networking-test-host-crash-ci-red
task: BL-3264
tasks: BL-3264
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0037 - A macOS test host crash in Surl.Networking.UnitTests on master was never filed

## Summary

The process auditor reported this at severity Low: A macOS test host crash in Surl.Networking.UnitTests on master was never filed

## Evidence

Location: `.github/workflows/ci.yml`

Run 51776144466 (master, 2e9d1d469, ended 2026-12-25T12:02:15Z): 'The active test run was aborted. Reason: Test host process crashed' on macos-latest, reported beside Surl.Networking.UnitTests. No task file names the run or the crash, and the next green run was 2026-12-26T21:07Z.

## Reproduction

Run from the repository root:

```powershell
gh run view 51776144466 --log-failed | Select-String 'test run was aborted'; git log --format='%h %cI %s' -S 'Test host process crashed' HEAD -- Tasks
```

- Expected: The crash is followed by a task that names it.
- Actual: The log shows 'Test host process crashed'; git log prints nothing.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
