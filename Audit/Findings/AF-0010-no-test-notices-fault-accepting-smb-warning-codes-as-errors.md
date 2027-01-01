---
id: AF-0010
title: No test notices --fault accepting SMB warning codes as errors
auditor: quality
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Application/Surl.Cli.UnitLibrary/FaultReplyShapes.cs:smb-error-severity-untested
task: BL-3247
tasks: BL-3247
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0010 - No test notices --fault accepting SMB warning codes as errors

## Summary

The quality auditor reported this at severity Medium: No test notices --fault accepting SMB warning codes as errors

## Evidence

Location: `Application/Surl.Cli.UnitLibrary/FaultReplyShapes.cs:248`

Changing 'status >= 0xC0000000' to 'status >= 0x80000000' leaves all 2533 fast tests passing. The refused SMB rows use 00000000, a seven-digit value and a non-hex value, and none uses a warning code. --fault 'error;scheme=smb;reply=80000005' would then start the server instead of being refused with exit code 2, and that code is a warning and not the error the option promises.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-smb'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Application/Surl.Cli.UnitLibrary/FaultReplyShapes.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('status >= 0xC0000000','status >= 0x80000000')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Application/Surl.Cli.UnitTests/Surl.Cli.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 2533, Total: 2533

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
