---
id: BL-3241
title: Fix AF-0004: SOCKS5 GSS-API tests for a wrong version and a wrong message type pass without those checks
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Proxy/Surl.Protocol.Socks.UnitTests/Socks5GssApiTests.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3241 — Fix AF-0004: SOCKS5 GSS-API tests for a wrong version and a wrong message type pass without those checks

## Goal

The defect the audit office reported as AF-0004 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0004 (Medium, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0004-socks5-gss-api-tests-for-a-wrong-version-and-a-wrong-message.md` on the `audit` branch.

Location: `Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary/Socks5GssApiNegotiation.cs:110`

Reducing 'head is null || head[0] != Version || head[1] != type' to 'head is null' leaves all 387 fast tests passing. The rows 'wrong version' and 'wrong message type' of ServeAsync_MalformedContextMessage_AnswersFailure (Socks5GssApiTests.cs:134-135) carry the one-byte token 0x60, which is no valid Kerberos token, so 01 FF is answered for the token and not for the header byte the row names. With the checks gone, a valid token under a wrong version or type would be accepted instead of answered 01 FF. A valid ticket is still needed, so this is not a login bypass.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-socks'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Proxy/Surl.Protocol.Socks.UnitLibrary/Socks5GssApiNegotiation.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('head is null || head[0] != Version || head[1] != type','head is null')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Proxy/Surl.Protocol.Socks.UnitTests/Surl.Protocol.Socks.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 387, Total: 387

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- The library was right; only the tests were wrong, so `touches` now names the test file. The "wrong version" and
  "wrong message type" rows are their own test with a valid ticket, and the other malformed rows assert the log note
  naming the context message ("zero length" also answered 01 FF for the token before).
- Checks removed one at a time, code restored after each: both head checks fail 2 tests, the version check 1, the type
  check 1, the zero length check 1 (of 387). The finding's reproduction on the commit: Failed 2, Passed 385.
- Fast suite: 109 projects, 43136 passed, 0 failed, 13 skipped; build and format clean.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. SOCKS5 GSS-API tests now fail when the context message's version, type or zero length check is removed
