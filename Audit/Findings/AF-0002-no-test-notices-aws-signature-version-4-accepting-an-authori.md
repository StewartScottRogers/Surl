---
id: AF-0002
title: No test notices AWS Signature Version 4 accepting an Authorization header that does not sign host
auditor: quality
severity: High
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Foundation/Surl.Authentication.UnitLibrary/AwsSigV4AuthenticationMethod.cs:header-form-unsigned-host-untested
task: BL-3239
tasks: BL-3239
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0002 - No test notices AWS Signature Version 4 accepting an Authorization header that does not sign host

## Summary

The quality auditor reported this at severity High: No test notices AWS Signature Version 4 accepting an Authorization header that does not sign host

## Evidence

Location: `Foundation/Surl.Authentication.UnitLibrary/AwsSigV4AuthenticationMethod.cs:207`

Removing '&& authorization.SignedHeaders.Contains("host")' from FindSignedRequestTime leaves all 1628 fast tests passing. The row 'host not signed' of SignedHeaders_WithoutWhatMustBeSigned_AreRefused (AwsSigV4AuthenticationMethodTests.cs:394) reuses the recorded signature, which was made over other headers, so the request is refused for a bad signature whether or not the host rule exists, and the test does not check the reason. With the rule gone, a request correctly signed without host would pass this check, and its signature would not be tied to one host. The presigned form's own host check is caught by a test.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-sig'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Foundation/Surl.Authentication.UnitLibrary/AwsSigV4AuthenticationMethod.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('value is not null && authorization.SignedHeaders.Contains("host")','value is not null')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Foundation/Surl.Authentication.UnitTests/Surl.Authentication.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1628, Total: 1628

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
