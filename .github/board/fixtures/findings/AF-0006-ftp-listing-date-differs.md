---
id: AF-0006
title: The FTP listing date differs from a real server
auditor: conformance
severity: Low
status: blocked
reason: Until another upstream build is pinned
key: conformance:fixture:ftp-listing-date-differs
task: none
tasks:
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed:
closed-how:
closed-by:
---
# AF-0006 - The FTP listing date differs from a real server

## Summary

Invented fixture for the board page preview; not a finding about Surl. The conformance auditor, Low.

## Evidence

Location: `Fixtures/ftp-listing-date-differs.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0006"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
- 2026-12-30: proposed -> blocked. Until another upstream build is pinned
