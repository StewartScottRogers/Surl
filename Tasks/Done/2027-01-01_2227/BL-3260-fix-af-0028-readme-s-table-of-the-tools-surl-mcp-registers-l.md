---
id: BL-3260
title: Fix AF-0028: README's table of the tools surl-mcp registers leaves out create_link, read_link and set_file_owner
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [README.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3260 — Fix AF-0028: README's table of the tools surl-mcp registers leaves out create_link, read_link and set_file_owner

## Goal

The defect the audit office reported as AF-0028 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0028 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0028-readme-s-table-of-the-tools-surl-mcp-registers-leaves-out-cr.md` on the `audit` branch.

Location: `README.md:568`

README says surl-mcp 'registers these tools:' and gives a table. Three tools are missing from it: create_link, read_link and set_file_owner, defined in Application/Surl.Mcp.UnitLibrary (CreateLinkTool.cs, ReadLinkTool.cs, SetFileOwnerTool.cs). Application/Surl.Mcp/README.md lines 41 to 43 and the stand-in wiki page both list them, so the documents also disagree.

Reproduction, from the finding:

Run from the repository root:

```powershell
$table = [regex]::Match((Get-Content README.md -Raw), '(?s)registers these tools:(.*?)A reset, snapshot').Groups[1].Value; Select-String -Path Application/Surl.Mcp.UnitLibrary/*Tool.cs -Pattern 'const string Name = "(\w+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Where-Object { -not $table.Contains($_) }
```

- Expected: No output: the table names every tool.
- Actual: create_link, read_link, set_file_owner

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- README's surl-mcp tool table now lists set_file_owner and create_link under `Change the stores` and read_link under `Read the stores back`. The finding's reproduction prints nothing. Whole-solution build with -warnaserror clean; fast suite 109 test projects, 43154 passed, 13 skipped, 0 failed.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. README's surl-mcp tool table names create_link, read_link and set_file_owner; AF-0028's reproduction prints nothing.
