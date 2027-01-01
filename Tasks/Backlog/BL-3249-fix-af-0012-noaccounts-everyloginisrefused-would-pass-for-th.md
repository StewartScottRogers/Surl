---
id: BL-3249
title: Fix AF-0012: NoAccounts_EveryLoginIsRefused would pass for the verdict AcceptedUnchecked
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Authentication.UnitTests/PasswordLoginPolicyTests.cs]
requirement: none
created: 2027-01-01
completed:
---
# BL-3249 — Fix AF-0012: NoAccounts_EveryLoginIsRefused would pass for the verdict AcceptedUnchecked

## Goal

The defect the audit office reported as AF-0012 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0012 (Low, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0012-noaccounts-everyloginisrefused-would-pass-for-the-verdict-ac.md` on the `audit` branch.

Location: `Foundation/Surl.Authentication.UnitTests/PasswordLoginPolicyTests.cs:38`

The test's only assertion is Assert.AreNotEqual(PasswordLoginVerdict.Accepted, verdict). PasswordLoginVerdict.AcceptedUnchecked, which servers treat as a successful login, satisfies it too, so the assertion does not prove the refusal the name promises. Found by reading; I did not test whether another test covers the same behaviour.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path Foundation/Surl.Authentication.UnitTests/PasswordLoginPolicyTests.cs -Pattern 'AreNotEqual\(PasswordLoginVerdict\.Accepted, verdict\)'
```

- Expected: No match: the test asserts the exact refusal verdict.
- Actual: PasswordLoginPolicyTests.cs:38: Assert.AreNotEqual(PasswordLoginVerdict.Accepted, verdict);

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [ ] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
