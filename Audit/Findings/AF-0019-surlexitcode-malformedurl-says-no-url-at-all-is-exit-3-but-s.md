---
id: AF-0019
title: SurlExitCode.MalformedUrl says no URL at all is exit 3, but surl exits 2
auditor: truthfulness
severity: High
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Foundation/Surl.Protocol.Abstractions.UnitLibrary/SurlExitCode.cs:malformed-url-no-url-false-doc-comment
task: BL-3251
tasks: BL-3251
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0019 - SurlExitCode.MalformedUrl says no URL at all is exit 3, but surl exits 2

## Summary

The truthfulness auditor reported this at severity High: SurlExitCode.MalformedUrl says no URL at all is exit 3, but surl exits 2

## Evidence

Location: `Foundation/Surl.Protocol.Abstractions.UnitLibrary/SurlExitCode.cs:42`

The comment on MalformedUrl (3) says: 'The listen URL cannot be parsed: no host, a bad IPv6 literal, a port outside 0-65535, or no URL at all.' With no listen URL surl writes 'surl: (2) no URL specified' and exits 2: CommandLineParser.NoUrlSpecified is '(2) no URL specified' (Application/Surl.Cli.UnitLibrary/CommandLineParser.cs:32), and surl --aihelp surl and exit-codes both say 2. ADR-0005 line 52 makes the same false statement, while ADR-0007 line 348 says 2.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Foundation/Surl.Protocol.Abstractions.UnitLibrary/SurlExitCode.cs -Pattern 'or no URL at all|MalformedUrl =' | ForEach-Object { $_.Line.Trim() }; dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false; "exit $LASTEXITCODE"
```

- Expected: The comment on MalformedUrl = 3 does not claim the no-URL case, or surl exits 3.
- Actual: The comment says 'or no URL at all' on MalformedUrl = 3; surl ends with exit 2.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
