---
id: AF-0027
title: The stand-in page and the glossary say StoreChange has nineteen members; it has 21
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Documentation/Wiki/Surl-As-A-Stand-In.md:store-change-count-false-statement
task: BL-3259
tasks: BL-3259
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0027 - The stand-in page and the glossary say StoreChange has nineteen members; it has 21

## Summary

The truthfulness auditor reported this at severity Medium: The stand-in page and the glossary say StoreChange has nineteen members; it has 21

## Evidence

Location: `Documentation/Wiki/Surl-As-A-Stand-In.md:370`

Line 352 speaks of 'the nineteen well-known ones', and line 370 says 'StoreKind stays frozen at its thirteen members and StoreChange at its nineteen'. Glossary.md:74 also says 'one of the nineteen well-known names'. The StoreChange enum has 21 members, OwnerChanged and LinkCreated being the last two. So both the count and the statement that the enum is frozen at it are false.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Documentation/Wiki/Surl-As-A-Stand-In.md,Documentation/Wiki/Glossary.md -Pattern 'nineteen' | ForEach-Object { "$($_.Filename):$($_.LineNumber)" }; (Select-String -Path Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChange.cs -Pattern '^    [A-Z]\w+,').Count
```

- Expected: The documents' count equals the number of members.
- Actual: Surl-As-A-Stand-In.md:352, Surl-As-A-Stand-In.md:370 and Glossary.md:74 say nineteen; the enum has 21.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
