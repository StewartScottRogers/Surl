---
id: AF-0004
title: SOCKS5 GSS-API tests for a wrong version and a wrong message type pass without those checks
auditor: quality
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary/Socks5GssApiNegotiation.cs:message-version-and-type-untested
task: BL-3241
tasks: BL-3241
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0004 - SOCKS5 GSS-API tests for a wrong version and a wrong message type pass without those checks

## Summary

The quality auditor reported this at severity Medium: SOCKS5 GSS-API tests for a wrong version and a wrong message type pass without those checks

## Evidence

Location: `Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary/Socks5GssApiNegotiation.cs:110`

Reducing 'head is null || head[0] != Version || head[1] != type' to 'head is null' leaves all 387 fast tests passing. The rows 'wrong version' and 'wrong message type' of ServeAsync_MalformedContextMessage_AnswersFailure (Socks5GssApiTests.cs:134-135) carry the one-byte token 0x60, which is no valid Kerberos token, so 01 FF is answered for the token and not for the header byte the row names. With the checks gone, a valid token under a wrong version or type would be accepted instead of answered 01 FF. A valid ticket is still needed, so this is not a login bypass.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-socks'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary/Socks5GssApiNegotiation.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('head is null || head[0] != Version || head[1] != type','head is null')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Proxy/Surl.Protocol.Socks.UnitTests/Surl.Protocol.Socks.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 387, Total: 387

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
