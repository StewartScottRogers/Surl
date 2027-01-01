---
id: BL-3248
title: Fix AF-0011: No test reads a config file or mailbox file of exactly 16777216 bytes
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/CommandLineParser.cs]
requirement: none
created: 2027-01-01
completed:
---
# BL-3248 — Fix AF-0011: No test reads a config file or mailbox file of exactly 16777216 bytes

## Goal

The defect the audit office reported as AF-0011 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0011 (Low, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0011-no-test-reads-a-config-file-or-mailbox-file-of-exactly-16777.md` on the `audit` branch.

Location: `Application/Surl.Cli.UnitLibrary/CommandLineParser.cs:547`

Changing > to >= in the size checks of CommandLineParser.cs:547 and MailboxFileReader.cs:95 leaves all 2533 fast tests passing. The tests use only MaxFileBytes + 1. A file of exactly 16777216 bytes would be refused with the message 'is larger than 16777216 bytes', which would be false. Rated Low because a user is very unlikely to meet that exact size.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-cli'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; foreach($p in @('CommandLineParser.cs','content.Length > ConfigFileText.MaxFileBytes','content.Length >= ConfigFileText.MaxFileBytes'),@('MailboxFileReader.cs','content.Length > MaxFileBytes','content.Length >= MaxFileBytes')){$f="$d/Application/Surl.Cli.UnitLibrary/$($p[0])"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace($p[1],$p[2])); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}}; dotnet test "$d/Application/Surl.Cli.UnitTests/Surl.Cli.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 2533, Total: 2533

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [ ] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
