---
id: BL-3259
title: Fix AF-0027: The stand-in page and the glossary say StoreChange has nineteen members; it has 21
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Wiki/Surl-As-A-Stand-In.md, Documentation/Wiki/Glossary.md, Documentation/Product/Requirements.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3259 — Fix AF-0027: The stand-in page and the glossary say StoreChange has nineteen members; it has 21

## Goal

The defect the audit office reported as AF-0027 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0027 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0027-the-stand-in-page-and-the-glossary-say-storechange-has-ninet.md` on the `audit` branch.

Location: `Documentation/Wiki/Surl-As-A-Stand-In.md:370`

Line 352 speaks of 'the nineteen well-known ones', and line 370 says 'StoreKind stays frozen at its thirteen members and StoreChange at its nineteen'. Glossary.md:74 also says 'one of the nineteen well-known names'. The StoreChange enum has 21 members, OwnerChanged and LinkCreated being the last two. So both the count and the statement that the enum is frozen at it are false.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path Documentation/Wiki/Surl-As-A-Stand-In.md,Documentation/Wiki/Glossary.md -Pattern 'nineteen' | ForEach-Object { "$($_.Filename):$($_.LineNumber)" }; (Select-String -Path Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChange.cs -Pattern '^    [A-Z]\w+,').Count
```

- Expected: The documents' count equals the number of members.
- Actual: Surl-As-A-Stand-In.md:352, Surl-As-A-Stand-In.md:370 and Glossary.md:74 say nineteen; the enum has 21.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Also corrected the same count in `Documentation/Product/Requirements.md` and stopped calling `StoreChange` frozen: members were added after ADR-0200. ADR-0200's dated text is left as written. `touches` widened to match.
- Fast suite: 109 test projects, 43154 passed, 0 failed, 13 skipped. Build with `-warnaserror` clean; format check exit 0.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. The stand-in page, glossary and requirements say StoreChange has 21 members (AF-0027)
