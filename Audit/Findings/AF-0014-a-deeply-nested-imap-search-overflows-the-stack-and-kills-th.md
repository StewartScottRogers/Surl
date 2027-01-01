---
id: AF-0014
title: A deeply nested IMAP SEARCH overflows the stack and kills the whole surl process
auditor: security
severity: High
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: security:Protocols/Mail/Surl.Protocol.Imap.UnitLibrary/ImapSearchParser.cs:read-key-recursion-unbounded
task: BL-3235
tasks: BL-3235
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0014 - A deeply nested IMAP SEARCH overflows the stack and kills the whole surl process

## Summary

The security auditor reported this at severity High: A deeply nested IMAP SEARCH overflows the stack and kills the whole surl process

## Evidence

Location: `Protocols/Mail/Surl.Protocol.Imap.UnitLibrary/ImapSearchParser.cs:137`

ReadKey, ReadGroupKey and ReadKeys recurse once per '(' (NOT and OR also recurse) with no depth bound. A command of 8100 '(' fits inside the default --max-line of 8192. After LOGIN and SELECT, stderr shows 'Stack overflow.' with about 4600 repeats of ReadKeys, ReadGroupKey, ReadKey, and the process exits, taking every listener and connection with it. Any logged-in user can do it, as can anyone under --allow-anonymous.

## Reproduction

Run from the repository root:

```powershell
dotnet publish Application/Surl.Console -c Release -p:PublishAot=false -m:2 -o "$env:TEMP\surl-sec" | Out-Null; $p = Start-Process "$env:TEMP\surl-sec\surl.exe" -ArgumentList '--user','probe:s3cr3t-probe','--allow-plaintext-auth','imap://127.0.0.1:18943/' -PassThru -WindowStyle Hidden -RedirectStandardOutput "$env:TEMP\surl-sec-imap.out" -RedirectStandardError "$env:TEMP\surl-sec-imap.err"; try { Start-Sleep 8; $c = [Net.Sockets.TcpClient]::new('127.0.0.1',18943); $b = [Text.Encoding]::ASCII.GetBytes("a LOGIN probe s3cr3t-probe`r`nb SELECT INBOX`r`nc SEARCH " + ('(' * 8100) + "`r`n"); $c.GetStream().Write($b); "server exited by itself: $($p.WaitForExit(60000))"; $c.Close() } finally { if (-not $p.HasExited) { Stop-Process -Id $p.Id } }; Get-Content "$env:TEMP\surl-sec-imap.err" | Select-String 'Stack overflow' | Select-Object -First 1
```

- Expected: server exited by itself: False, no 'Stack overflow' line, and a tagged BAD for a search nested too deep.
- Actual: server exited by itself: True, then 'Stack overflow.'

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
