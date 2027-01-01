---
id: AF-0007
title: No test sends an HTTP/2, HTTP/3 or resumable upload of exactly the upload limit
auditor: quality
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Protocols/Http/Surl.Protocol.Http.UnitLibrary:upload-of-exactly-the-limit-untested
task: BL-3244
tasks: BL-3244
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0007 - No test sends an HTTP/2, HTTP/3 or resumable upload of exactly the upload limit

## Summary

The quality auditor reported this at severity Medium: No test sends an HTTP/2, HTTP/3 or resumable upload of exactly the upload limit

## Evidence

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs:73`

Changing > to >= in the limit checks of Http2HttpRequestBody.cs:77, Http3HttpRequestBody.cs:73, HttpRequestAnswerer.ResumableUploads.cs:310 and HttpRequestAnswerer.DraftResumableUploads.cs:127 and 309 leaves all 1998 fast tests passing, each change alone and all together. The tests go past the limit but never exactly to it. An upload of exactly --max-filesize bytes would then be refused as too large instead of stored. The same change to the announced-length check in HttpRequestAnswerer.cs is caught.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-limit'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; foreach($p in @('Http2HttpRequestBody.cs','received > maxUploadBytes','received >= maxUploadBytes'),@('Http3HttpRequestBody.cs','received > maxUploadBytes','received >= maxUploadBytes'),@('HttpRequestAnswerer.ResumableUploads.cs','joined.Bytes!.Length > maxBytes','joined.Bytes!.Length >= maxBytes'),@('HttpRequestAnswerer.DraftResumableUploads.cs','capture.Length > maxBytes','capture.Length >= maxBytes')){$f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/$($p[0])"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace($p[1],$p[2])); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}}; dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
