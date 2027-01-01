---
id: AF-0026
title: surl --aihelp control lists a closed set of store names for reset and snapshot, but the endpoint accepts others
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Control.cs:stores-query-names-false-help
task: BL-3258
tasks: BL-3258
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0026 - surl --aihelp control lists a closed set of store names for reset and snapshot, but the endpoint accepts others

## Summary

The truthfulness auditor reported this at severity Medium: surl --aihelp control lists a closed set of store names for reset and snapshot, but the endpoint accepts others

## Evidence

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Control.cs:13`

The page says the stores query key takes names 'each one of' thirteen built-in names, 'or memcached on an instance that serves memcached or memcacheds', and that an unknown name is answered 400. On an http instance started with --webdav, POST /v1/reset?stores= answered 204 for webdav, routes, sse and compression_dictionaries, none of which the page names, and GET /v1/stores lists all four. The endpoint's own 400 message names them as valid. Documentation/Wiki/Surl-As-A-Stand-In.md ('The built-in names are ...') gives the same thirteen.

## Reproduction

Run from the repository root:

```powershell
$t = Join-Path $env:TEMP ([guid]::NewGuid()); dotnet publish Application/Surl.Console -c Release -p:PublishAot=false -o $t/surl | Out-Null; Set-Content $t/token ('t' * 40); $p = Start-Process $t/surl/surl -ArgumentList '--webdav','--allow-uploads','--allow-anonymous','--control','http://127.0.0.1:18711','--control-token-file',"`"$t/token`"",'http://127.0.0.1:18712/' -PassThru -RedirectStandardOutput $t/out -RedirectStandardError $t/err; try { Start-Sleep 8; (Invoke-WebRequest -Method Options http://127.0.0.1:18712/).Headers.Allow; 'webdav','routes','sse','compression_dictionaries' | ForEach-Object { "$_ $((Invoke-WebRequest -Method Post -Headers @{ Authorization = 'Bearer ' + 't' * 40 } http://127.0.0.1:18711/v1/reset?stores=$_).StatusCode)" } } finally { Stop-Process -Id $p.Id }; & $t/surl/surl --help --webdav | Select-Object -Skip 3 -First 3
```

- Expected: 400 for each of the four names, or the page names them.
- Actual: webdav 204, routes 204, sse 204, compression_dictionaries 204.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
