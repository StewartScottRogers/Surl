---
id: BL-3251
title: Fix AF-0019: SurlExitCode.MalformedUrl says no URL at all is exit 3, but surl exits 2
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/SurlExitCode.cs, Documentation/Planning/Decisions/ADR-0005-surls-exit-code-table.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3251 — Fix AF-0019: SurlExitCode.MalformedUrl says no URL at all is exit 3, but surl exits 2

## Goal

The defect the audit office reported as AF-0019 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0019 (High, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0019-surlexitcode-malformedurl-says-no-url-at-all-is-exit-3-but-s.md` on the `audit` branch.

Location: `Foundation/Surl.Protocol.Abstractions.UnitLibrary/SurlExitCode.cs:42`

The comment on MalformedUrl (3) says: 'The listen URL cannot be parsed: no host, a bad IPv6 literal, a port outside 0-65535, or no URL at all.' With no listen URL surl writes 'surl: (2) no URL specified' and exits 2: CommandLineParser.NoUrlSpecified is '(2) no URL specified' (Application/Surl.Cli.UnitLibrary/CommandLineParser.cs:32), and surl --aihelp surl and exit-codes both say 2. ADR-0005 line 52 makes the same false statement, while ADR-0007 line 348 says 2.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path Foundation/Surl.Protocol.Abstractions.UnitLibrary/SurlExitCode.cs -Pattern 'or no URL at all|MalformedUrl =' | ForEach-Object { $_.Line.Trim() }; dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false; "exit $LASTEXITCODE"
```

- Expected: The comment on MalformedUrl = 3 does not claim the no-URL case, or surl exits 3.
- Actual: The comment says 'or no URL at all' on MalformedUrl = 3; surl ends with exit 2.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- The comment now says a command line with no listen URL is FailedInit (2). ADR-0005's MalformedUrl row, which the finding also names, made the same claim and is corrected too (added to touches).
- Reproduction run 2027-01-01: the comment line no longer claims the case; surl still writes '(2) no URL specified' and exits 2.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. The MalformedUrl comment and ADR-0005 now say surl with no listen URL exits 2
