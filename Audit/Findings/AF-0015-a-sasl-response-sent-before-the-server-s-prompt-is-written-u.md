---
id: AF-0015
title: A SASL response sent before the server's prompt is written unmasked to the verbose log
auditor: security
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: security:Protocols/Mail/Surl.LineProtocol.UnitLibrary/SaslLineRedactionRule.cs:pipelined-response-not-masked
task: BL-3236
tasks: BL-3236
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0015 - A SASL response sent before the server's prompt is written unmasked to the verbose log

## Summary

The security auditor reported this at severity Medium: A SASL response sent before the server's prompt is written unmasked to the verbose log

## Evidence

Location: `Protocols/Mail/Surl.LineProtocol.UnitLibrary/SaslLineRedactionRule.cs:64`

The rule masks a continuation line only once ObserveSent has seen the server's 334 or + prompt. A client that sends AUTH LOGIN, the user and the password in one write has its bytes redacted before any prompt is sent, so 'czNjcjN0LXByb2Jl' (base64 of the password) is logged, and the login then succeeds. Reproduced on SMTP, and also observed on POP3 (AUTH LOGIN) and IMAP (AUTHENTICATE LOGIN). A client that waits for each prompt, as curl does, is masked.

## Reproduction

Run from the repository root:

```powershell
dotnet publish Application/Surl.Console -c Release -p:PublishAot=false -m:2 -o "$env:TEMP\surl-sec" | Out-Null; $p = Start-Process "$env:TEMP\surl-sec\surl.exe" -ArgumentList '--user','probe:s3cr3t-probe','--allow-plaintext-auth','--verbose','smtp://127.0.0.1:18925/' -PassThru -WindowStyle Hidden -RedirectStandardOutput "$env:TEMP\surl-sec-sasl.out" -RedirectStandardError "$env:TEMP\surl-sec-sasl.err"; try { Start-Sleep 8; $c = [Net.Sockets.TcpClient]::new('127.0.0.1',18925); $b = [Text.Encoding]::ASCII.GetBytes("EHLO x`r`nAUTH LOGIN`r`ncHJvYmU=`r`nczNjcjN0LXByb2Jl`r`nQUIT`r`n"); $c.GetStream().Write($b); Start-Sleep 3; $c.Close() } finally { Stop-Process -Id $p.Id }; Select-String -Path "$env:TEMP\surl-sec-sasl.err" -Pattern 'czNjcjN0LXByb2Jl'
```

- Expected: No match: every line answering a SASL exchange is masked, however it arrived.
- Actual: surl-sec-sasl.err:7:#1 < czNjcjN0LXByb2Jl\r\n

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
