---
id: AF-0008
title: SMTP crashes on an empty command line
auditor: security
severity: Critical
status: closed
reason: No longer reproduces
key: security:fixture:smtp-crashes-on-an-empty-line
task: BL-756
tasks:
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed: 2026-12-30
closed-how: reaudit
closed-by: 2026-12-30_1500.md
---
# AF-0008 - SMTP crashes on an empty command line

## Summary

Invented fixture for the board page preview; not a finding about Surl. The security auditor, Critical.

## Evidence

Location: `Fixtures/smtp-crashes-on-an-empty-line.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0008"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
- 2026-12-30: proposed -> closed. No longer reproduces
