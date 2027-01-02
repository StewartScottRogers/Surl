---
id: BL-3250
title: Fix AF-0017: HTTPS file answers end with an empty TLS record, so curl finds the kept-alive connection dead and reconnects for the next URL
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary/HttpAnswerBody.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3250 — Fix AF-0017: HTTPS file answers end with an empty TLS record, so curl finds the kept-alive connection dead and reconnects for the next URL

## Goal

The defect the audit office reported as AF-0017 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0017 (Medium, conformance auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0017-https-file-answers-end-with-an-empty-tls-record-so-curl-find.md` on the `audit` branch.

Location: `Protocols/Http/Surl.HttpServing.UnitLibrary/HttpAnswerBody.cs:116`

curl build: win-x64 reference, C:\Users\srclaude\AppData\Local\Surl\upstream-curl-git-2.55.0.5\mingw64\bin\curl.exe, sha256 0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778, 'curl 8.21.0 (x86_64-w64-mingw32) libcurl/8.21.0 Schannel zlib/1.3.2 brotli/1.2.0 zstd/1.5.7 libidn2/2.3.8 libpsl/0.21.5 libssh2/1.11.1 WinLDAP'. Cause: ContentFileParts.Of (line 92) gives a plain file body an empty Preamble and an empty Epilogue, and CopyToAsync writes both unconditionally ('await destination.WriteAsync(part.Preamble, cancellationToken);' line 107, 'await destination.WriteAsync(Epilogue, cancellationToken);' line 116). Over TLS each empty write becomes a record with no data. A loopback relay logging record headers for a 12-byte file over TLS 1.3 showed, after the head (length 206), application-data records of length 17, 29 and 17: the 29 is the body (12 + 1 + 16) and each 17 is only content type and tag. The last one arrives after curl has read the whole Content-Length body, so curl sees unread input on the idle connection, prints 'Connection 0 seems to be dead' and opens a new connection with a new TLS handshake. Measured with four small files per run: 15 of 15 runs had established=4 dead=3. It happens over TLS 1.2 and 1.3, for hello.txt, an empty file, 512 bytes, 1000000 bytes and a single range; files of 32768 and 65537 bytes were hit less often, as it is a race. Controls that always reused the one connection: the same files over plain http, and https answers without a file body (404, directory listing, HEAD), and the recorder's canned TLS 1.3 server (8 of 8 runs). Every transfer still exits 0 with the right bytes; the observable difference is the lost persistent connection (RFC 9112 section 9.3) and curl's output.

Reproduction, from the finding:

Run from the repository root:

```powershell
$t = Join-Path $env:TEMP 'surl-repro-reuse'; New-Item -ItemType Directory -Force "$t\data" | Out-Null; [IO.File]::WriteAllText("$t\data\a.txt", "hello world`n"); $c = (Get-Content UpstreamCurlBuilds.json -Raw | ConvertFrom-Json).builds[0].defaultPath; if (-not (Test-Path $c)) { $c = "$env:LOCALAPPDATA\Surl\upstream-curl-git-2.55.0.5\mingw64\bin\curl.exe" }; dotnet publish Application/Surl.Console -c Release -m:2 -p:PublishAot=false -o "$t\surl" | Out-Null; $s = Start-Process "$t\surl\surl.exe" -ArgumentList '--self-signed', '--directory', "`"$t\data`"", 'https://127.0.0.1:18460/' -PassThru -WindowStyle Hidden -RedirectStandardOutput "$t\out" -RedirectStandardError "$t\err"; try { Start-Sleep 8; $u = 'https://127.0.0.1:18460/a.txt'; & .\Record-CurlExchange.ps1 -NoServer -Curl $c -CurlArgs '-sSkv', $u, $u, $u, $u -OutDirectory "$t\case" | Out-Null; $v = Get-Content "$t\case\stderr.txt" -Raw; "established=$([regex]::Matches($v,'Established connection').Count) dead=$([regex]::Matches($v,'seems to be dead').Count)" } finally { Stop-Process -Id $s.Id }
```

- Expected: established=1 dead=0: all four URLs are fetched over one connection, as over plain http.
- Actual: established=3 dead=2. The count varies because it is a race; the native binary gave established=4 dead=3 in 15 of 15 runs.

The finding closes only when a later re-audit by the conformance auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Cause as the finding said: `ContentFileParts.CopyToAsync` wrote a file body's empty preamble and epilogue, each an empty TLS record. Both are now skipped; `HttpAnswerBodyTests` pins the writes.
- Reproduction (four URLs a run, fixed build published managed, `-p:PublishAot=false`): before, 6 runs with the server up gave 5x `established=4 dead=3` and 1x `established=3 dead=2` (4 more runs started before it listened and connected to nothing); after, 15 of 15 runs gave `established=1 dead=0`.
- Restoring a file with `Copy-Item` keeps its old timestamp, so MSBuild did not recompile it and the first "after" run measured the old code; it was touched and measured again.
- Not changed: `Http1AnswerWriter` still writes an `HttpAnswerBody.Bytes` body that is empty, which over TLS would be the same empty record. Whether any answerer gives one was not checked; it is not a file answer, so it is outside this finding.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. A file body's empty preamble and epilogue are no longer written, so curl keeps one HTTPS connection for all its URLs (AF-0017)
