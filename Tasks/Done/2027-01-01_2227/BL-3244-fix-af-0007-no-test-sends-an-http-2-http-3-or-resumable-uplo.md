---
id: BL-3244
title: Fix AF-0007: No test sends an HTTP/2, HTTP/3 or resumable upload of exactly the upload limit
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3244 — Fix AF-0007: No test sends an HTTP/2, HTTP/3 or resumable upload of exactly the upload limit

## Goal

The defect the audit office reported as AF-0007 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0007 (Medium, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0007-no-test-sends-an-http-2-http-3-or-resumable-upload-of-exactl.md` on the `audit` branch.

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3HttpRequestBody.cs:73`

Changing > to >= in the limit checks of Http2HttpRequestBody.cs:77, Http3HttpRequestBody.cs:73, HttpRequestAnswerer.ResumableUploads.cs:310 and HttpRequestAnswerer.DraftResumableUploads.cs:127 and 309 leaves all 1998 fast tests passing, each change alone and all together. The tests go past the limit but never exactly to it. An upload of exactly --max-filesize bytes would then be refused as too large instead of stored. The same change to the announced-length check in HttpRequestAnswerer.cs is caught.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-limit'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; foreach($p in @('Http2HttpRequestBody.cs','received > maxUploadBytes','received >= maxUploadBytes'),@('Http3HttpRequestBody.cs','received > maxUploadBytes','received >= maxUploadBytes'),@('HttpRequestAnswerer.ResumableUploads.cs','joined.Bytes!.Length > maxBytes','joined.Bytes!.Length >= maxBytes'),@('HttpRequestAnswerer.DraftResumableUploads.cs','capture.Length > maxBytes','capture.Length >= maxBytes')){$f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/$($p[0])"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace($p[1],$p[2])); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}}; dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Only tests were missing; no production code changed, so touches now names the test project.
- Five tests send exactly the limit: HTTP/2 body, HTTP/3 PUT, tus final concatenation, draft creation body and draft PATCH. Each alone fails when its check is changed from > to >=; the finding's reproduction now fails with 5 of 2004 tests.
- 2027-01-01, factory closed: stopped before integrating. The work is on origin branch `factory/BL-3244`; the lane reported the fast suite and format check exit 0. Left to do: integrate (.claude/commands/task-run.md, Integration steps).
- 2027-01-01, resumed: rebased on d8746e2f1; reproduction gives a failed run (5 of 2004), build clean, fast suite 43144 passed, 0 failed, 13 skipped in 109 projects, format check exit 0.


## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Tests now send uploads of exactly the upload limit over HTTP/2, HTTP/3 and resumable uploads; the AF-0007 reproduction fails as expected.
