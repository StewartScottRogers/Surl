---
id: BL-3240
title: Fix AF-0003: No test notices SMTP accepting AUTH after STARTTLS without a new EHLO
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3240 — Fix AF-0003: No test notices SMTP accepting AUTH after STARTTLS without a new EHLO

## Goal

The defect the audit office reported as AF-0003 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0003 (High, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0003-no-test-notices-smtp-accepting-auth-after-starttls-without-a.md` on the `audit` branch.

Location: `Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs:485`

StartSessionOver must forget the hello after STARTTLS (RFC 3207 section 4.2). Removing 'isExtendedHello = false;' leaves all 330 fast tests passing, although AuthRefusal would then no longer answer '503 5.5.1 Send EHLO first' to an AUTH sent straight after the upgrade. Removing 'accountName = null;' from the same method also passes, so a fault rule scoped to an account would still match after the login was dropped. The STARTTLS tests always send EHLO again before the next command that depends on it.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-smtp'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('        isExtendedHello = false;','')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Mail/Surl.Protocol.Smtp.UnitTests/Surl.Protocol.Smtp.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 330, Total: 330

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Two tests added to `SmtpStartTlsTests`; no production code changed. Each fails with its line removed: `isExtendedHello = false;` and `accountName = null;`.
- The reproduction now reports Failed: 1, Passed: 332. Fast suite: 43136 passed, 0 failed, 13 skipped (109 projects).
- Removing `mailLoginVerdict = null;` or `transaction = null;` from `StartSessionOver` still passes every SMTP test. Outside AF-0003; reported to the coordinator, not filed.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Two tests fail when STARTTLS keeps the extended hello or the account name
