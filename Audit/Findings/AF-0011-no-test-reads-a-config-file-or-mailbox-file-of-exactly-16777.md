---
id: AF-0011
title: No test reads a config file or mailbox file of exactly 16777216 bytes
auditor: quality
severity: Low
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Application/Surl.Cli.UnitLibrary:file-of-exactly-the-size-limit-untested
task: BL-3248
tasks: BL-3248
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0011 - No test reads a config file or mailbox file of exactly 16777216 bytes

## Summary

The quality auditor reported this at severity Low: No test reads a config file or mailbox file of exactly 16777216 bytes

## Evidence

Location: `Application/Surl.Cli.UnitLibrary/CommandLineParser.cs:547`

Changing > to >= in the size checks of CommandLineParser.cs:547 and MailboxFileReader.cs:95 leaves all 2533 fast tests passing. The tests use only MaxFileBytes + 1. A file of exactly 16777216 bytes would be refused with the message 'is larger than 16777216 bytes', which would be false. Rated Low because a user is very unlikely to meet that exact size.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-cli'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; foreach($p in @('CommandLineParser.cs','content.Length > ConfigFileText.MaxFileBytes','content.Length >= ConfigFileText.MaxFileBytes'),@('MailboxFileReader.cs','content.Length > MaxFileBytes','content.Length >= MaxFileBytes')){$f="$d/Application/Surl.Cli.UnitLibrary/$($p[0])"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace($p[1],$p[2])); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}}; dotnet test "$d/Application/Surl.Cli.UnitTests/Surl.Cli.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 2533, Total: 2533

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
