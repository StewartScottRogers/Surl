---
id: BL-3238
title: Fix AF-0001: No test notices an HTTP/3 upload shorter than its content-length being stored
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3238 — Fix AF-0001: No test notices an HTTP/3 upload shorter than its content-length being stored

## Goal

The defect the audit office reported as AF-0001 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0001 (High, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0001-no-test-notices-an-http-3-upload-shorter-than-its-content-le.md` on the `audit` branch.

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs:84`

Dropping '|| stream.HasContentLengthMismatch' from EndOutcome leaves all 1998 fast tests passing. A temporary probe test showed the effect: an HTTP/3 PUT announcing content-length 8 and sending 4 bytes is refused and stores nothing today, but with the change it notes 'PUT /short.txt: 201, 4 bytes stored' and the truncated file is kept (the stream is still reset). The same change in Http2HttpRequestBody.cs is caught by DiscardAsync_ShorterThanItsContentLength_IsIncompleteWithAMismatch. The HTTP/3 test ServeAsync_DataNotAddingUpToContentLength_ResetsAndStopsWithMessageError uses a GET and checks only the reset.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-h3'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('stream.HasRequestBodyEndedEarly || stream.HasContentLengthMismatch','stream.HasRequestBodyEndedEarly')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Test-only fix: `Http3ConnectionServerTests.ServeAsync_PutShorterThanItsContentLength_StoresNothing` (an HTTP/3
  `PUT` announcing `content-length` 8 and sending 4 bytes stores no file). `Http3HttpRequestBody.cs` is unchanged.
  With `|| stream.HasContentLengthMismatch` removed the finding's reproduction gives 1 failed, 1998 passed.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. A test now fails when an HTTP/3 upload shorter than its content-length would be stored (AF-0001).
