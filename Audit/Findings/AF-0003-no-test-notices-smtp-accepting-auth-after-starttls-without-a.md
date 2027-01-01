---
id: AF-0003
title: No test notices SMTP accepting AUTH after STARTTLS without a new EHLO
auditor: quality
severity: High
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs:starttls-session-reset-untested
task: BL-3240
tasks: BL-3240
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0003 - No test notices SMTP accepting AUTH after STARTTLS without a new EHLO

## Summary

The quality auditor reported this at severity High: No test notices SMTP accepting AUTH after STARTTLS without a new EHLO

## Evidence

Location: `Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs:485`

StartSessionOver must forget the hello after STARTTLS (RFC 3207 section 4.2). Removing 'isExtendedHello = false;' leaves all 330 fast tests passing, although AuthRefusal would then no longer answer '503 5.5.1 Send EHLO first' to an AUTH sent straight after the upgrade. Removing 'accountName = null;' from the same method also passes, so a fault rule scoped to an account would still match after the login was dropped. The STARTTLS tests always send EHLO again before the next command that depends on it.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-smtp'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('        isExtendedHello = false;','')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Mail/Surl.Protocol.Smtp.UnitTests/Surl.Protocol.Smtp.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 330, Total: 330

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
