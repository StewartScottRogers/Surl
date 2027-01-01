---
id: AF-0006
title: The Digest test row 'nc of seven digits' passes without the eight-digit rule
auditor: quality
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Foundation/Surl.Authentication.UnitLibrary/DigestAnswer.cs:nonce-count-length-untested
task: BL-3243
tasks: BL-3243
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0006 - The Digest test row 'nc of seven digits' passes without the eight-digit rule

## Summary

The quality auditor reported this at severity Medium: The Digest test row 'nc of seven digits' passes without the eight-digit rule

## Evidence

Location: `Foundation/Surl.Authentication.UnitLibrary/DigestAnswer.cs:57`

Removing '&& parameters["nc"].Length == 8' leaves all 1628 fast tests passing. The row 'nc of seven digits' (DigestAuthenticationMethodTests.cs:273) replaces nc=00000001 with nc=0000001 in a finished answer whose response was computed over eight digits, so it is refused for the wrong response and not for the length. With the rule gone, a client that computes its response over a short nc would be let in where it is refused today. It still needs the right password.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-nc'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Foundation/Surl.Authentication.UnitLibrary/DigestAnswer.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('&& parameters["nc"].Length == 8','')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Foundation/Surl.Authentication.UnitTests/Surl.Authentication.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1628, Total: 1628

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
