---
id: BL-3258
title: Fix AF-0026: surl --aihelp control lists a closed set of store names for reset and snapshot, but the endpoint accepts others
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Control.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3258 — Fix AF-0026: surl --aihelp control lists a closed set of store names for reset and snapshot, but the endpoint accepts others

## Goal

The defect the audit office reported as AF-0026 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0026 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0026-surl-aihelp-control-lists-a-closed-set-of-store-names-for-re.md` on the `audit` branch.

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Control.cs:13`

The page says the stores query key takes names 'each one of' thirteen built-in names, 'or memcached on an instance that serves memcached or memcacheds', and that an unknown name is answered 400. On an http instance started with --webdav, POST /v1/reset?stores= answered 204 for webdav, routes, sse and compression_dictionaries, none of which the page names, and GET /v1/stores lists all four. The endpoint's own 400 message names them as valid. Documentation/Wiki/Surl-As-A-Stand-In.md ('The built-in names are ...') gives the same thirteen.

Reproduction, from the finding:

Run from the repository root:

```powershell
$t = Join-Path $env:TEMP ([guid]::NewGuid()); dotnet publish Application/Surl.Console -c Release -p:PublishAot=false -o $t/surl | Out-Null; Set-Content $t/token ('t' * 40); $p = Start-Process $t/surl/surl -ArgumentList '--webdav','--allow-uploads','--allow-anonymous','--control','http://127.0.0.1:18711','--control-token-file',"`"$t/token`"",'http://127.0.0.1:18712/' -PassThru -RedirectStandardOutput $t/out -RedirectStandardError $t/err; try { Start-Sleep 8; (Invoke-WebRequest -Method Options http://127.0.0.1:18712/).Headers.Allow; 'webdav','routes','sse','compression_dictionaries' | ForEach-Object { "$_ $((Invoke-WebRequest -Method Post -Headers @{ Authorization = 'Bearer ' + 't' * 40 } http://127.0.0.1:18711/v1/reset?stores=$_).StatusCode)" } } finally { Stop-Process -Id $p.Id }; & $t/surl/surl --help --webdav | Select-Object -Skip 3 -First 3
```

- Expected: 400 for each of the four names, or the page names them.
- Actual: webdav 204, routes 204, sse 204, compression_dictionaries 204.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- The endpoint was right; the page was wrong. `surl --aihelp control` now says the `stores` key takes the thirteen
  built-in names or the name of any other store the instance holds, naming `memcached`, `routes`, `sse`,
  `compression_dictionaries` and `webdav`, and that a built-in store not held is a 409.
- The reproduction still answers 204 for the four names; it now meets the other branch of "Expected" (the page names
  them). Measured on a published surl: a plain http instance also holds `routes`, `sse` and `compression_dictionaries`.
- Also changed, beyond `touches`: the page's test in `AiHelpTextTests` and one sentence of
  `Documentation/Wiki/Surl-As-A-Stand-In.md`, which the finding quotes.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. surl --aihelp control now says the stores key takes any store the instance holds, not a closed set (AF-0026).
