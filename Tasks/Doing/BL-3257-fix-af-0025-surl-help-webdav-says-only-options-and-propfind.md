---
id: BL-3257
title: Fix AF-0025: surl --help --webdav says only OPTIONS and PROPFIND are answered; surl serves the full set of WebDAV write and lock methods
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs]
requirement: none
created: 2027-01-01
completed:
---
# BL-3257 — Fix AF-0025: surl --help --webdav says only OPTIONS and PROPFIND are answered; surl serves the full set of WebDAV write and lock methods

## Goal

The defect the audit office reported as AF-0025 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0025 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0025-surl-help-webdav-says-only-options-and-propfind-are-answered.md` on the `audit` branch.

Location: `Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs:160`

The help says --webdav 'Lets the http and https servers answer the WebDAV methods built so far (RFC 4918): OPTIONS, with the DAV and Allow fields, and PROPFIND'. The short line says 'Answer WebDAV PROPFIND', and surl --aihelp security says it 'lets the http and https servers answer WebDAV OPTIONS and PROPFIND'. A live surl with --webdav --allow-uploads --allow-anonymous answered OPTIONS with an Allow that also names MKCOL, DELETE, COPY, MOVE, PROPPATCH, LOCK and UNLOCK, and answered MKCOL 201. HttpRequestAnswerer.WebDav.cs:52 is where those methods are served.

Reproduction, from the finding:

Run from the repository root:

```powershell
$t = Join-Path $env:TEMP ([guid]::NewGuid()); dotnet publish Application/Surl.Console -c Release -p:PublishAot=false -o $t/surl | Out-Null; Set-Content $t/token ('t' * 40); $p = Start-Process $t/surl/surl -ArgumentList '--webdav','--allow-uploads','--allow-anonymous','--control','http://127.0.0.1:18711','--control-token-file',"`"$t/token`"",'http://127.0.0.1:18712/' -PassThru -RedirectStandardOutput $t/out -RedirectStandardError $t/err; try { Start-Sleep 8; (Invoke-WebRequest -Method Options http://127.0.0.1:18712/).Headers.Allow; 'webdav','routes','sse','compression_dictionaries' | ForEach-Object { "$_ $((Invoke-WebRequest -Method Post -Headers @{ Authorization = 'Bearer ' + 't' * 40 } http://127.0.0.1:18711/v1/reset?stores=$_).StatusCode)" } } finally { Stop-Process -Id $p.Id }; & $t/surl/surl --help --webdav | Select-Object -Skip 3 -First 3
```

- Expected: The methods in the help text are the WebDAV methods in the Allow field.
- Actual: Allow: OPTIONS, GET, HEAD, PUT, MKCOL, DELETE, COPY, MOVE, PROPFIND, PROPPATCH, LOCK, UNLOCK. The help names only OPTIONS and PROPFIND.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [ ] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
