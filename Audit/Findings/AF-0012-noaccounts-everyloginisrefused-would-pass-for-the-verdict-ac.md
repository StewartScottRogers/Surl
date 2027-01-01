---
id: AF-0012
title: NoAccounts_EveryLoginIsRefused would pass for the verdict AcceptedUnchecked
auditor: quality
severity: Low
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Foundation/Surl.Authentication.UnitTests/PasswordLoginPolicyTests.cs:no-accounts-refused-weak-assertion
task: BL-3249
tasks: BL-3249
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0012 - NoAccounts_EveryLoginIsRefused would pass for the verdict AcceptedUnchecked

## Summary

The quality auditor reported this at severity Low: NoAccounts_EveryLoginIsRefused would pass for the verdict AcceptedUnchecked

## Evidence

Location: `Foundation/Surl.Authentication.UnitTests/PasswordLoginPolicyTests.cs:38`

The test's only assertion is Assert.AreNotEqual(PasswordLoginVerdict.Accepted, verdict). PasswordLoginVerdict.AcceptedUnchecked, which servers treat as a successful login, satisfies it too, so the assertion does not prove the refusal the name promises. Found by reading; I did not test whether another test covers the same behaviour.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Foundation/Surl.Authentication.UnitTests/PasswordLoginPolicyTests.cs -Pattern 'AreNotEqual\(PasswordLoginVerdict\.Accepted, verdict\)'
```

- Expected: No match: the test asserts the exact refusal verdict.
- Actual: PasswordLoginPolicyTests.cs:38: Assert.AreNotEqual(PasswordLoginVerdict.Accepted, verdict);

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
