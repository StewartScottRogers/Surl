---
id: BL-3243
title: Fix AF-0006: The Digest test row 'nc of seven digits' passes without the eight-digit rule
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Authentication.UnitTests/DigestAuthenticationMethodTests.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3243 — Fix AF-0006: The Digest test row 'nc of seven digits' passes without the eight-digit rule

## Goal

The defect the audit office reported as AF-0006 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0006 (Medium, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0006-the-digest-test-row-nc-of-seven-digits-passes-without-the-ei.md` on the `audit` branch.

Location: `Foundation/Surl.Authentication.UnitLibrary/DigestAnswer.cs:57`

Removing '&& parameters["nc"].Length == 8' leaves all 1628 fast tests passing. The row 'nc of seven digits' (DigestAuthenticationMethodTests.cs:273) replaces nc=00000001 with nc=0000001 in a finished answer whose response was computed over eight digits, so it is refused for the wrong response and not for the length. With the rule gone, a client that computes its response over a short nc would be let in where it is refused today. It still needs the right password.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-nc'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Foundation/Surl.Authentication.UnitLibrary/DigestAnswer.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('&& parameters["nc"].Length == 8','')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Foundation/Surl.Authentication.UnitTests/Surl.Authentication.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1628, Total: 1628

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

The fix is test-only: `DigestAnswer.cs` was right. `Answer_RightResponseOverAnNcNotEightHexDigits_IsRefused` signs each refused nc (seven digits, nine digits, not hex), so only its form can refuse it. The old 'nc not hex' row had the same flaw. With the length rule removed, 2 of 1629 fail (seven and nine digits); with the hex rule removed, 1 fails; the code was restored. The finding's reproduction now fails its test run, as expected.

Follow-up seen, not widened into this task: removing `parameters["qop"] == "auth"` still leaves all 1629 tests passing, because the 'qop=auth-int' row changes qop after the response is computed.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. The Digest nc tests sign the refused nc, so each fails when its rule is removed (AF-0006; re-audit closes it).
