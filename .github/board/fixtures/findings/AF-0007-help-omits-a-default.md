---
id: AF-0007
title: A help page omits a default
auditor: truthfulness
severity: Low
status: rejected
reason: The page states it under another heading
key: truthfulness:fixture:help-omits-a-default
task: none
tasks:
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed:
closed-how:
closed-by:
---
# AF-0007 - A help page omits a default

## Summary

Invented fixture for the board page preview; not a finding about Surl. The truthfulness auditor, Low.

## Evidence

Location: `Fixtures/help-omits-a-default.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0007"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
- 2026-12-30: proposed -> rejected. The page states it under another heading
