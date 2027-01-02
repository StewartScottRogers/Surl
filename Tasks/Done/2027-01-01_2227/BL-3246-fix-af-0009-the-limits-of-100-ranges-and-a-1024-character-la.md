---
id: BL-3246
title: Fix AF-0009: The limits of 100 ranges and a 1024-character Last-Event-ID are not pinned by any test
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRangeSelection.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3246 — Fix AF-0009: The limits of 100 ranges and a 1024-character Last-Event-ID are not pinned by any test

## Goal

The defect the audit office reported as AF-0009 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0009 (Medium, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0009-the-limits-of-100-ranges-and-a-1024-character-last-event-id.md` on the `audit` branch.

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRangeSelection.cs:19`

Changing MaxRanges from 100 to 101, and LastEventIdMaxLength (HttpRequestAnswerer.EventStreams.cs:17) from 1024 to 1023 or 1025, leaves all 1998 fast tests passing. HttpRangeSelectionTests builds its input from HttpRangeSelection.MaxRanges itself, so it follows the constant wherever it moves. At the boundary, the change decides whether a client gets its ranges or the whole file, and whether its Last-Event-ID is honoured. A much larger MaxRanges of 1000 is caught.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-bounds'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRangeSelection.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('MaxRanges = 100','MaxRanges = 101')); $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.EventStreams.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('LastEventIdMaxLength = 1024','LastEventIdMaxLength = 1023')); dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Tests only: the range tests now use literal 100/101 instead of MaxRanges, and a new test sends a 1024- and a 1025-character Last-Event-ID.
- Reproduction on 2027-01-01 (MaxRanges 101, LastEventId 1023): 2 failed of 2008. With 1025 instead of 1023: 2 failed of 2008.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Tests now pin the limits of 100 ranges and a 1024-character Last-Event-ID (AF-0009)
