---
id: AF-0025
title: surl --help --webdav says only OPTIONS and PROPFIND are answered; surl serves the full set of WebDAV write and lock methods
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs:webdav-methods-false-help
task: BL-3257
tasks: BL-3257
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0025 - surl --help --webdav says only OPTIONS and PROPFIND are answered; surl serves the full set of WebDAV write and lock methods

## Summary

The truthfulness auditor reported this at severity Medium: surl --help --webdav says only OPTIONS and PROPFIND are answered; surl serves the full set of WebDAV write and lock methods

## Evidence

Location: `Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs:160`

The help says --webdav 'Lets the http and https servers answer the WebDAV methods built so far (RFC 4918): OPTIONS, with the DAV and Allow fields, and PROPFIND'. The short line says 'Answer WebDAV PROPFIND', and surl --aihelp security says it 'lets the http and https servers answer WebDAV OPTIONS and PROPFIND'. A live surl with --webdav --allow-uploads --allow-anonymous answered OPTIONS with an Allow that also names MKCOL, DELETE, COPY, MOVE, PROPPATCH, LOCK and UNLOCK, and answered MKCOL 201. HttpRequestAnswerer.WebDav.cs:52 is where those methods are served.

## Reproduction

Run from the repository root:

```powershell
$t = Join-Path $env:TEMP ([guid]::NewGuid()); dotnet publish Application/Surl.Console -c Release -p:PublishAot=false -o $t/surl | Out-Null; Set-Content $t/token ('t' * 40); $p = Start-Process $t/surl/surl -ArgumentList '--webdav','--allow-uploads','--allow-anonymous','--control','http://127.0.0.1:18711','--control-token-file',"`"$t/token`"",'http://127.0.0.1:18712/' -PassThru -RedirectStandardOutput $t/out -RedirectStandardError $t/err; try { Start-Sleep 8; (Invoke-WebRequest -Method Options http://127.0.0.1:18712/).Headers.Allow; 'webdav','routes','sse','compression_dictionaries' | ForEach-Object { "$_ $((Invoke-WebRequest -Method Post -Headers @{ Authorization = 'Bearer ' + 't' * 40 } http://127.0.0.1:18711/v1/reset?stores=$_).StatusCode)" } } finally { Stop-Process -Id $p.Id }; & $t/surl/surl --help --webdav | Select-Object -Skip 3 -First 3
```

- Expected: The methods in the help text are the WebDAV methods in the Allow field.
- Actual: Allow: OPTIONS, GET, HEAD, PUT, MKCOL, DELETE, COPY, MOVE, PROPFIND, PROPPATCH, LOCK, UNLOCK. The help names only OPTIONS and PROPFIND.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
