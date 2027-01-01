---
id: AF-0005
title: No test notices TFTP serving a request whose last byte is not zero
auditor: quality
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary/TftpRequest.cs:missing-terminator-untested
task: BL-3242
tasks: BL-3242
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0005 - No test notices TFTP serving a request whose last byte is not zero

## Summary

The quality auditor reported this at severity Medium: No test notices TFTP serving a request whose last byte is not zero

## Evidence

Location: `Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary/TftpRequest.cs:43`

Removing '&& datagram[^1] == 0' leaves all 180 fast tests passing. The unterminated row of ServeAsync_MalformedFirstDatagram_IsAnsweredWithError4 ends in 'octet' with no zero. Without the check the parser still cuts off the last byte, reads the mode 'octe' and refuses that instead, so the row passes for another reason. An unterminated last option value, such as blksize 5120, would lose its last digit and be served as 512 instead of answered ERROR 4.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-tftp'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary/TftpRequest.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace(' && datagram[^1] == 0','')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/FileTransfer/Surl.Protocol.Tftp.UnitTests/Surl.Protocol.Tftp.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 180, Total: 180

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
