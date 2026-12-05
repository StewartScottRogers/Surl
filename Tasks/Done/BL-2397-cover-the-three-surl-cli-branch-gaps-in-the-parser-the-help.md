---
id: BL-2397
title: Cover the three Surl.Cli branch gaps in the parser, the help pages and --write-out
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2397 — Cover the three Surl.Cli branch gaps in the parser, the help pages and --write-out

## Goal

`Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary` reports 100% line and 100% branch coverage, up from 100% line and 98.92% branch.

## Context

Coverage audit of `factory/phase-1` at 224e673a3 (2026-12-05, `Measure-CodeQuality.ps1`, fast tests). Every line is
covered; three members miss branch outcomes. Cobertura line numbers below are the collector's, from the merged
reports of every test project that covers this library.

| Member | Declared at | Cx | CRAP | Branch % | Partly covered line |
| --- | --- | ---: | ---: | ---: | --- |
| `CommandLineParser.ActOnAcceptedArgument` | `Application/Surl.Cli.UnitLibrary/CommandLineParser.cs:408` | 6 | 6 | 82.5 | 408: 33 of 40 outcomes |
| `HelpText.CategoryPageLines` | `Application/Surl.Cli.UnitLibrary/HelpText.cs:120` | 3 | 3 | 75 | 123: 1 of 2 |
| `WriteOutFormat.Resolve` | `Application/Surl.Cli.UnitLibrary/WriteOutFormat.cs:72` | 1 | 1 | 73.81 | 72: 31 of 42 |

- `ActOnAcceptedArgument` is one expression: a chain of `??` over `ActOnAcceptedMailOption`,
  `ActOnAcceptedContentOption`, `ActOnAcceptedMessagingOption`, the `--user-ldap` check and a `switch` on the long
  name (`--fault`, `--set-cookie`, `--group`, `-K`/`--config`, `--url`, `--control`, `-x`/`--proxy`, default). The
  missing outcomes are among those arms and the `??` short-circuits: one arm returning non-null (a refusal) where a
  test only sees null, or the reverse.
- `CategoryPageLines`, line 123: `options.Length == 0 ? heading : ...`. Only one side is ever taken. If no row of
  `HelpCategories.All` can have zero options, that arm is dead code: pin that with a test and remove the arm (an
  empty `OptionLines` must then still give the same page) rather than excluding it.
- `Resolve` is a `switch` on nine variable names that the compiler turns into length and character dispatch. Every
  name is already tested (`%{exchange_id}` ... `%{time_total}`); the missing outcomes are unknown names that reach a
  dispatch bucket and then fail the final comparison, for example a name the length of `scheme` or `json` that is
  not that name.

## Acceptance criteria

- [x] `Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary` (after a full run) reports `ActOnAcceptedArgument`
      line 408 at 40 of 40 branch outcomes, with each test named for the option and outcome it shows.
- [x] `HelpText.CategoryPageLines` is at 100% branch coverage: either a test reaches the empty-category page, or a
      test pins that every `HelpCategories.All` row has an option and the dead arm is removed with the `--help`
      output unchanged (the existing `HelpTextTests` pass untouched).
- [x] `WriteOutFormat.Resolve` line 72 is at 42 of 42, through tests that write unknown `%{...}` names and assert
      the `surl: unknown --write-out variable` warning for each.
- [x] No `[ExcludeFromCodeCoverage]` is added, and the report shows `Surl.Cli.UnitLibrary` at 100 / 100 with no
      method past complexity 10.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Filed by the coverage audit for `test-writer`. No complexity or CRAP threshold is exceeded; this is coverage only.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Surl.Cli.UnitLibrary branch gaps closed; Measure-CodeQuality reports 0 failing members
