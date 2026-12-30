---
id: AF-0005
title: A lane's step is never published
auditor: process
severity: Low
status: deferred
reason: After the next release
key: process:fixture:lane-step-is-never-published
task: none
tasks:
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed:
closed-how:
closed-by:
---
# AF-0005 - A lane's step is never published

## Summary

Invented fixture for the board page preview; not a finding about Surl. The process auditor, Low.

## Evidence

Location: `Fixtures/lane-step-is-never-published.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0005"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
- 2026-12-30: proposed -> deferred. After the next release
