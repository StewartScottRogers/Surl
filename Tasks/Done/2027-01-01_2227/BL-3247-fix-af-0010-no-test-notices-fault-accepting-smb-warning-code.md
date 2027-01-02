---
id: BL-3247
title: Fix AF-0010: No test notices --fault accepting SMB warning codes as errors
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitTests/CommandLineParserFaultTests.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3247 — Fix AF-0010: No test notices --fault accepting SMB warning codes as errors

## Goal

The defect the audit office reported as AF-0010 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0010 (Medium, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0010-no-test-notices-fault-accepting-smb-warning-codes-as-errors.md` on the `audit` branch.

Location: `Application/Surl.Cli.UnitLibrary/FaultReplyShapes.cs:248`

Changing 'status >= 0xC0000000' to 'status >= 0x80000000' leaves all 2533 fast tests passing. The refused SMB rows use 00000000, a seven-digit value and a non-hex value, and none uses a warning code. --fault 'error;scheme=smb;reply=80000005' would then start the server instead of being refused with exit code 2, and that code is a warning and not the error the option promises.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-smb'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Application/Surl.Cli.UnitLibrary/FaultReplyShapes.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('status >= 0xC0000000','status >= 0x80000000')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Application/Surl.Cli.UnitTests/Surl.Cli.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 2533, Total: 2533

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Test-only fix: SMB warning-code rows (80000005, BFFFFFFF) refused and C0000000 accepted in CommandLineParserFaultTests. The production code was already right.
- 2027-01-01 (resumed): reproduction now fails 2 of 2536 Cli tests with the change planted; temporary worktree removed. Build clean, fast suite 43142 passed, 13 skipped, 0 failed across 109 test projects; format clean.

- 2027-01-01, factory closed: stopped while verifying. The work is on origin branch `factory/BL-3247`; its suite result was never reported, so build and test it before integrating.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Tests now refuse SMB warning codes as --fault error replies; AF-0010's planted change fails 2 tests
