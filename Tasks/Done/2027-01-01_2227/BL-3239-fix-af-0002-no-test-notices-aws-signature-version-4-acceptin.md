---
id: BL-3239
title: Fix AF-0002: No test notices AWS Signature Version 4 accepting an Authorization header that does not sign host
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Authentication.UnitLibrary/AwsSigV4AuthenticationMethod.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3239 — Fix AF-0002: No test notices AWS Signature Version 4 accepting an Authorization header that does not sign host

## Goal

The defect the audit office reported as AF-0002 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0002 (High, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0002-no-test-notices-aws-signature-version-4-accepting-an-authori.md` on the `audit` branch.

Location: `Foundation/Surl.Authentication.UnitLibrary/AwsSigV4AuthenticationMethod.cs:207`

Removing '&& authorization.SignedHeaders.Contains("host")' from FindSignedRequestTime leaves all 1628 fast tests passing. The row 'host not signed' of SignedHeaders_WithoutWhatMustBeSigned_AreRefused (AwsSigV4AuthenticationMethodTests.cs:394) reuses the recorded signature, which was made over other headers, so the request is refused for a bad signature whether or not the host rule exists, and the test does not check the reason. With the rule gone, a request correctly signed without host would pass this check, and its signature would not be tied to one host. The presigned form's own host check is caught by a test.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-sig'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Foundation/Surl.Authentication.UnitLibrary/AwsSigV4AuthenticationMethod.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('value is not null && authorization.SignedHeaders.Contains("host")','value is not null')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Foundation/Surl.Authentication.UnitTests/Surl.Authentication.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1628, Total: 1628

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

The library was already right; only the test was missing. `VerifyAsync_ARightSignatureThatDoesNotSignHost_IsRefusedAsMalformedCredentials` signs a request by the specification without `host` and replaces the row `host not signed`, which was refused for its signature. With the host rule removed it fails (1 of 1628), and the finding's reproduction now reports that failed run.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. A test now fails when AWS Signature Version 4 accepts a rightly made signature that does not sign host
