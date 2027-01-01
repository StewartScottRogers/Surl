---
id: AF-0028
title: README's table of the tools surl-mcp registers leaves out create_link, read_link and set_file_owner
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:README.md:surl-mcp-tool-table-false-statement
task: BL-3260
tasks: BL-3260
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0028 - README's table of the tools surl-mcp registers leaves out create_link, read_link and set_file_owner

## Summary

The truthfulness auditor reported this at severity Medium: README's table of the tools surl-mcp registers leaves out create_link, read_link and set_file_owner

## Evidence

Location: `README.md:568`

README says surl-mcp 'registers these tools:' and gives a table. Three tools are missing from it: create_link, read_link and set_file_owner, defined in Application/Surl.Mcp.UnitLibrary (CreateLinkTool.cs, ReadLinkTool.cs, SetFileOwnerTool.cs). Application/Surl.Mcp/README.md lines 41 to 43 and the stand-in wiki page both list them, so the documents also disagree.

## Reproduction

Run from the repository root:

```powershell
$table = [regex]::Match((Get-Content README.md -Raw), '(?s)registers these tools:(.*?)A reset, snapshot').Groups[1].Value; Select-String -Path Application/Surl.Mcp.UnitLibrary/*Tool.cs -Pattern 'const string Name = "(\w+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Where-Object { -not $table.Contains($_) }
```

- Expected: No output: the table names every tool.
- Actual: create_link, read_link, set_file_owner

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
