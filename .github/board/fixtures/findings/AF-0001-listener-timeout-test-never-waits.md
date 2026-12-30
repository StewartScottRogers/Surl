---
id: AF-0001
title: A test named for a listener timeout never waits
auditor: quality
severity: Medium
status: proposed
reason:
key: quality:fixture:listener-timeout-test-never-waits
task: none
tasks:
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed:
closed-how:
closed-by:
---
# AF-0001 - A test named for a listener timeout never waits

## Summary

Invented fixture for the board page preview; not a finding about Surl. The quality auditor, Medium.

## Evidence

Location: `Fixtures/listener-timeout-test-never-waits.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0001"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
