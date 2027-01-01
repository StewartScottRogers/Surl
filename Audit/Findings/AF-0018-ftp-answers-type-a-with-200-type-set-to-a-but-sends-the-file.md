---
id: AF-0018
title: FTP answers 'TYPE A' with '200 Type set to A' but sends the file's bare LF line ends unconverted
auditor: conformance
severity: Medium
status: rejected
reason: ADR-0052 chose unchanged bytes so SIZE and REST stay exact. Surly Cookbook Author approved on 2027-01-01.
key: conformance:Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs:type-a-retr-not-converted-to-crlf
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0018 - FTP answers 'TYPE A' with '200 Type set to A' but sends the file's bare LF line ends unconverted

## Summary

The conformance auditor reported this at severity Medium: FTP answers 'TYPE A' with '200 Type set to A' but sends the file's bare LF line ends unconverted

## Evidence

Location: `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs:435`

curl build: win-x64 reference, C:\Users\srclaude\AppData\Local\Surl\upstream-curl-git-2.55.0.5\mingw64\bin\curl.exe, sha256 0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778, 'curl 8.21.0 (x86_64-w64-mingw32) libcurl/8.21.0 Schannel zlib/1.3.2 brotli/1.2.0 zstd/1.5.7 libidn2/2.3.8 libpsl/0.21.5 libssh2/1.11.1 WinLDAP'. With --use-ascii (-B, or ;type=a) curl sends 'TYPE A' and surl answers '200 Type set to A', but AnswerTypeAsync (lines 435-448) only returns that reply and keeps no state, so RETR sends the stored bytes as they are. RFC 959 section 3.1.1.1 says that for the ASCII type the sender converts the data to NVT-ASCII and that CRLF marks the end of a line of text. A file holding 'one LF two LF' is saved by curl with bare LFs. Control: the recorder's canned FTP server sending 'one CRLF two CRLF' is saved by the same curl command as 6F-6E-65-0D-0A-74-77-6F-0D-0A, so curl passes on what the server sends. The case must be measured with -o: on Windows curl writes --use-ascii output to stdout in text mode and adds the CRs itself, which hides the difference. Some real servers also leave ASCII downloads unconverted, which triage may weigh. Explained by ADR-0052: decision 4 says TYPE A 'is accepted and changes nothing: files are sent and stored as their bytes, so SIZE, REST and byte ranges stay exact', and it lists converting line ends under TYPE A as rejected; its supporting measurement (row 39) was of stdout in text mode.

## Reproduction

Run from the repository root:

```powershell
$t = Join-Path $env:TEMP 'surl-repro-ascii'; New-Item -ItemType Directory -Force "$t\data" | Out-Null; [IO.File]::WriteAllText("$t\data\lf.txt", "one`ntwo`n"); $c = (Get-Content UpstreamCurlBuilds.json -Raw | ConvertFrom-Json).builds[0].defaultPath; if (-not (Test-Path $c)) { $c = "$env:LOCALAPPDATA\Surl\upstream-curl-git-2.55.0.5\mingw64\bin\curl.exe" }; dotnet publish Application/Surl.Console -c Release -m:2 -p:PublishAot=false -o "$t\surl" | Out-Null; $s = Start-Process "$t\surl\surl.exe" -ArgumentList '--allow-anonymous', '--directory', "`"$t\data`"", 'ftp://127.0.0.1:18461/' -PassThru -WindowStyle Hidden -RedirectStandardOutput "$t\out" -RedirectStandardError "$t\err"; try { Start-Sleep 8; & .\Record-CurlExchange.ps1 -NoServer -Curl $c -CurlArgs '-sSv', '--use-ascii', '-o', "$t\got.txt", 'ftp://127.0.0.1:18461/lf.txt' -OutDirectory "$t\case" | Out-Null; (Get-Content "$t\case\stderr.txt" | Select-String 'TYPE|Type set').Line; [BitConverter]::ToString([IO.File]::ReadAllBytes("$t\got.txt")) } finally { Stop-Process -Id $s.Id }
```

- Expected: > TYPE A, < 200 Type set to A, then 6F-6E-65-0D-0A-74-77-6F-0D-0A (each line ended CRLF).
- Actual: > TYPE A, < 200 Type set to A, then 6F-6E-65-0A-74-77-6F-0A (bare LF).

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. ADR-0052 chose unchanged bytes so SIZE and REST stay exact. Surly Cookbook Author approved on 2027-01-01.
- 2027-01-01: deferred -> rejected. ADR-0052 chose unchanged bytes so SIZE and REST stay exact. Surly Cookbook Author approved on 2027-01-01.
