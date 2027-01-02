---
id: BL-3254
title: Fix AF-0022: surl --aihelp exit-codes misstates how a missing --cacert file is reported
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ExitCodes.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3254 — Fix AF-0022: surl --aihelp exit-codes misstates how a missing --cacert file is reported

## Goal

The defect the audit office reported as AF-0022 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0022 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0022-surl-aihelp-exit-codes-misstates-how-a-missing-cacert-file-i.md` on the `audit` branch.

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ExitCodes.cs:10`

The page says a failure writes either 'surl: (N) <message>' or 'surl: option --<name>: <reason>' and the 'try' line, and that with -s a refused command line is always written. A --cacert file that does not exist (exit 2) writes two lines, 'surl: The file ... provided to --cacert does not exist' and 'surl: option --cacert: is badly used here', with no (2) and no try line. With -s it writes nothing. So it matches neither form, and the option-refusal form is not always written. The lines are made in ServerTlsComposition.DescribeTlsFileFailure (Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs:372). The overview page repeats the claim that a refused option or argument writes the try line. ADR-0010 line 59 records the two-line form as upstream curl's, so the help is what is wrong.

Reproduction, from the finding:

Run from the repository root:

```powershell
dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false -- --self-signed --cacert nosuch.pem https://127.0.0.1:0/; "exit $LASTEXITCODE"; dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false -- -s --self-signed --cacert nosuch.pem https://127.0.0.1:0/; "exit $LASTEXITCODE"
```

- Expected: Either 'surl: (2) ...', or the option line followed by the try line and written with -s too, as the page says.
- Actual: First run: 'surl: The file 'nosuch.pem' provided to --cacert does not exist', 'surl: option --cacert: is badly used here', exit 2, no try line. Second run: no output, exit 2.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- The help was wrong, not the behaviour (ADR-0010 records the two-line form as upstream curl's), so the reproduction's output is unchanged: the two lines and exit 2, and nothing with `-s`. The exit-codes page now says exactly that, and the overview no longer says every refusal writes the `try` line.
- The page quotes the two `--cacert` lines, so they joined the list in `Prose_EverySurlLineQuoted_IsOneTheCodeWrites`.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. surl --aihelp exit-codes and overview now say how a missing --cacert file is reported
