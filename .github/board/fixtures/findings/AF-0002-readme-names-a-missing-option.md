---
id: AF-0002
title: The README names an option <b>surl</b> does not have
auditor: truthfulness
severity: Medium
status: proposed
reason:
key: truthfulness:fixture:readme-names-a-missing-option
task: none
tasks:
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed:
closed-how:
closed-by:
---
# AF-0002 - The README names an option <b>surl</b> does not have

## Summary

Invented fixture for the board page preview; not a finding about Surl. The truthfulness auditor, Medium.

## Evidence

Location: `Fixtures/readme-names-a-missing-option.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0002"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
