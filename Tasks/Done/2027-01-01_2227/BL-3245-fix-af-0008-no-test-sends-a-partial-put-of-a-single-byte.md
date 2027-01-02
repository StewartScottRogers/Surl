---
id: BL-3245
title: Fix AF-0008: No test sends a partial PUT of a single byte
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpPutContentRange.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3245 — Fix AF-0008: No test sends a partial PUT of a single byte

## Goal

The defect the audit office reported as AF-0008 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0008 (Medium, quality auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0008-no-test-sends-a-partial-put-of-a-single-byte.md` on the `audit` branch.

Location: `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpPutContentRange.cs:70`

Changing 'last < first' to 'last <= first' leaves all 1998 fast tests passing. A valid one-byte range such as 'Content-Range: bytes 5-5/10' would then be read as unreadable and the PUT refused, so a client resuming an upload with one byte left could not finish it.

Reproduction, from the finding:

Run from the repository root:

```powershell
$d=Join-Path $env:TEMP 'surl-qa-patch'; git -c core.longpaths=true worktree add --detach $d HEAD 2>&1 | Out-Null; $f="$d/Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpPutContentRange.cs"; $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText($f, $t.Replace('last < first)','last <= first)')); if([IO.File]::ReadAllText($f) -eq $t){throw 'not changed'}; dotnet test "$d/Protocols/Http/Surl.Protocol.Http.UnitTests/Surl.Protocol.Http.UnitTests.csproj" -m:2 --nologo --filter 'TestCategory!=Integration'; git -c core.longpaths=true worktree remove --force $d
```

- Expected: A failed test run.
- Actual: Passed! - Failed: 0, Passed: 1998, Total: 1998

The finding closes only when a later re-audit by the quality auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- Surl Lane Software Engineer: the code was right and only the test was missing. Added
  `AnswerAsync_PartialPutOfASingleByte_PatchesThatByte` (two rows). With the finding's mutation
  and the new test, the reproduction run from a temporary worktree reports Failed 2, Passed 2004,
  Total 2006. Whole fast suite: 109 test projects passed, 43149 tests, 13 skipped.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. A partial PUT of a single byte is tested; AF-0008's mutation now fails the Http tests
