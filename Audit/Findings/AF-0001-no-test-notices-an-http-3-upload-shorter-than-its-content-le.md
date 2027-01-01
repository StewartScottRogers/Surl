---
id: AF-0001
title: No test notices an HTTP/3 upload shorter than its content-length being stored
auditor: quality
severity: High
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs:content-length-mismatch-untested
task: BL-3238
tasks: BL-3238
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0001 - No test notices an HTTP/3 upload shorter than its content-length being stored

## Summary

The quality auditor reported this at severity High: No test notices an HTTP/3 upload shorter than its content-length being stored

## Evidence

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs:84`

Dropping '|| stream.HasContentLengthMismatch' from EndOutcome leaves all 1998 fast tests passing. A temporary probe test showed the effect: an HTTP/3 PUT announcing content-length 8 and sending 4 bytes is refused and stores nothing today, but with the change it notes 'PUT /short.txt: 201, 4 bytes stored' and the truncated file is kept (the stream is still reset). The same change in Http2HttpRequestBody.cs is caught by DiscardAsync_ShorterThanItsContentLength_IsIncompleteWithAMismatch. The HTTP/3 test ServeAsync_DataNotAddingUpToContentLength_ResetsAndStopsWithMessageError uses a GET and checks only the reset.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-h3'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('stream.HasRequestBodyEndedEarly || stream.HasContentLengthMismatch','stream.HasRequestBodyEndedEarly')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
