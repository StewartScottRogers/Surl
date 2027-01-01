---
id: AF-0009
title: The limits of 100 ranges and a 1024-character Last-Event-ID are not pinned by any test
auditor: quality
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: quality:Protocols/Http/Surl.Protocol.Http.UnitLibrary:range-count-and-last-event-id-limits-unpinned
task: BL-3246
tasks: BL-3246
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0009 - The limits of 100 ranges and a 1024-character Last-Event-ID are not pinned by any test

## Summary

The quality auditor reported this at severity Medium: The limits of 100 ranges and a 1024-character Last-Event-ID are not pinned by any test

## Evidence

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRangeSelection.cs:19`

Changing MaxRanges from 100 to 101, and LastEventIdMaxLength (HttpRequestAnswerer.EventStreams.cs:17) from 1024 to 1023 or 1025, leaves all 1998 fast tests passing. HttpRangeSelectionTests builds its input from HttpRangeSelection.MaxRanges itself, so it follows the constant wherever it moves. At the boundary, the change decides whether a client gets its ranges or the whole file, and whether its Last-Event-ID is honoured. A much larger MaxRanges of 1000 is caught.

## Reproduction

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-bounds'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRangeSelection.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('MaxRanges = 100','MaxRanges = 101')); $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.EventStreams.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('LastEventIdMaxLength = 1024','LastEventIdMaxLength = 1023')); dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
