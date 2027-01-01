---
id: AF-0008
title: No test sends a partial PUT of a single byte
auditor: quality
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpPutContentRange.cs:single-byte-range-untested
task: BL-3245
tasks: BL-3245
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0008 - No test sends a partial PUT of a single byte

## Summary

The quality auditor reported this at severity Medium: No test sends a partial PUT of a single byte

## Evidence

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpPutContentRange.cs:70`

Changing 'last < first' to 'last <= first' leaves all 1998 fast tests passing. A valid one-byte range such as 'Content-Range: bytes 5-5/10' would then be read as unreadable and the PUT refused, so a client resuming an upload with one byte left could not finish it.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-patch'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpPutContentRange.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('last < first)','last <= first)')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
