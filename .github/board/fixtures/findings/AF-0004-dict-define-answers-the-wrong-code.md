---
id: AF-0004
title: DICT DEFINE answers the wrong status code
auditor: conformance
severity: High
status: accepted
reason: Upstream curl reads it as a failure
key: conformance:fixture:dict-define-answers-the-wrong-code
task: BL-762
tasks: BL-101, BL-762
found: 2026-12-30
found-at: 0000000000000000000000000000000000000000
scorecard: 2026-12-30_1200.md
closed:
closed-how:
closed-by:
---
# AF-0004 - DICT DEFINE answers the wrong status code

## Summary

Invented fixture for the board page preview; not a finding about Surl. The conformance auditor, High.

## Evidence

Location: `Fixtures/dict-define-answers-the-wrong-code.cs`

Text such as <img src=x onerror=alert(1)> must show as written.

## Reproduction

Run from the repository root:

```powershell
## a comment inside the fence
dotnet test --filter "Name=AF-0004"
```

- Expected: the test passes
- Actual: the test fails

## Re-audits

## Log

- 2026-12-30: filed proposed.
- 2026-12-30: proposed -> accepted. Upstream curl reads it as a failure
