---
id: AF-0003
title: Verbose output shows a login password
auditor: security
severity: High
status: accepted
reason: A secret must not be logged
key: security:fixture:verbose-output-shows-a-password
task: BL-496
tasks: BL-101, BL-496
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed:
closed-how:
closed-by:
---
# AF-0003 - Verbose output shows a login password

## Summary

Invented fixture for the board page preview; not a finding about Surl. The security auditor, High.

## Evidence

Location: `Fixtures/verbose-output-shows-a-password.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0003"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
- 2026-12-30: proposed -> accepted. A secret must not be logged
