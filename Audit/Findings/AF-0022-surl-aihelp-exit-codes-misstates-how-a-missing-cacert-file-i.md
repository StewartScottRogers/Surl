---
id: AF-0022
title: surl --aihelp exit-codes misstates how a missing --cacert file is reported
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ExitCodes.cs:missing-cacert-report-false-help
task: BL-3254
tasks: BL-3254
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0022 - surl --aihelp exit-codes misstates how a missing --cacert file is reported

## Summary

The truthfulness auditor reported this at severity Medium: surl --aihelp exit-codes misstates how a missing --cacert file is reported

## Evidence

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ExitCodes.cs:10`

The page says a failure writes either 'surl: (N) <message>' or 'surl: option --<name>: <reason>' and the 'try' line, and that with -s a refused command line is always written. A --cacert file that does not exist (exit 2) writes two lines, 'surl: The file ... provided to --cacert does not exist' and 'surl: option --cacert: is badly used here', with no (2) and no try line. With -s it writes nothing. So it matches neither form, and the option-refusal form is not always written. The lines are made in ServerTlsComposition.DescribeTlsFileFailure (Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs:372). The overview page repeats the claim that a refused option or argument writes the try line. ADR-0010 line 59 records the two-line form as upstream curl's, so the help is what is wrong.

## Reproduction

Run from the repository root:

```powershell
dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false -- --self-signed --cacert nosuch.pem https://127.0.0.1:0/; "exit $LASTEXITCODE"; dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false -- -s --self-signed --cacert nosuch.pem https://127.0.0.1:0/; "exit $LASTEXITCODE"
```

- Expected: Either 'surl: (2) ...', or the option line followed by the try line and written with -s too, as the page says.
- Actual: First run: 'surl: The file 'nosuch.pem' provided to --cacert does not exist', 'surl: option --cacert: is badly used here', exit 2, no try line. Second run: no output, exit 2.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
