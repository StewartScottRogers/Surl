---
id: BL-3242
title: Fix AF-0005: No test notices TFTP serving a request whose last byte is not zero
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Tftp.UnitTests]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3242 — Fix AF-0005: No test notices TFTP serving a request whose last byte is not zero

## Goal

The defect the audit office reported as AF-0005 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0005 (Medium, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0005-no-test-notices-tftp-serving-a-request-whose-last-byte-is-no.md` on the `audit` branch.

Location: `Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary/TftpRequest.cs:43`

Removing '&& datagram[^1] == 0' leaves all 180 fast tests passing. The unterminated row of ServeAsync_MalformedFirstDatagram_IsAnsweredWithError4 ends in 'octet' with no zero. Without the check the parser still cuts off the last byte, reads the mode 'octe' and refuses that instead, so the row passes for another reason. An unterminated last option value, such as blksize 5120, would lose its last digit and be served as 512 instead of answered ERROR 4.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-tftp'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary/TftpRequest.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace(' && datagram[^1] == 0','')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/FileTransfer/Surl.Protocol.Tftp.UnitTests/Surl.Protocol.Tftp.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 180, Total: 180

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

The defect is the missing test, so only `TftpProtocolServerTests` changed; `TftpRequest.cs` is untouched and `touches` was corrected to the test project. With `&& datagram[^1] == 0` removed, the new data row and `ServeAsync_LastOptionValueNotZeroTerminated_IsAnsweredWithError4` both fail (2 failed, 180 passed), in this worktree and by the finding's reproduction.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. A TFTP request whose last byte is not zero is now tested to be answered ERROR 4.
