---
id: BL-2488
title: Read store seeds from the command line and -K file
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2460]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2488 — Read store seeds from the command line and -K file

## Goal

`surl` reads ADR-0200's repeatable store-seed option, on the command line and as a `-K` file line, into
`SurlCommandLine` as data (store name, operation name, argument values), and refuses a malformed item with exit 2.
Applying the seeds is BL-2489's work.

## Context

ADR-0200 decision 5 (the option's name, item grammar, `OptionArgumentType` and categories), ADR-0101 decision 3 (the
item grammar `--fault` uses), ADR-0124 decision 4 ("Configured as data"). The option table is
`Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs`. Readers are in `OptionArgumentReader.cs`
(`OptionArgumentReading<T>`), and the `--fault` reader is the closest model. `-K` files are read by the existing
config-file reader with no change, since every option there is also a `-K` line.

The root `CLAUDE.md` ("`surl --aihelp`") makes this option unfinished until its `OptionArgumentType` and category
pages exist. `AiHelpFactsTests.EveryOption_HasAnArgumentTypeAndAllowedValues` and
`AiHelpTextTests.Answer_EveryOption_AppearsInAllAndInEveryTopicItsCategoriesName` must pass in this task. Topic
prose comes later (BL-2493). The parser checks the item's shape and the store-name syntax (`StoreName`). Whether the
store and operation exist is only known at start (BL-2489).

## Acceptance criteria

- [x] Tests in `Surl.Cli.UnitTests` show two seed items on the command line and one in a `-K` file read into `SurlCommandLine` in the order given, with their store, operation and arguments.
- [x] Tests show each malformed item ADR-0200 lists (no store, an invalid store name, no operation, a broken argument) refused with ADR-0200's `surl: option ...` text and exit code 2 (`SurlExitCode` as ADR-0200 names).
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass with the option present in `--aihelp all` and in each of its categories' topics.
- [x] `--help` output tests pass, the option shown or hidden from the short list as ADR-0200 says.
- [x] `dotnet build Application/Surl.Cli.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: a server-side option with no curl counterpart.
- Stand-in: "Configuration as data": a `-K` file prepares the stores a test needs, for any language.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): the option is `--seed <store>:<operation>[;<argument>=<value>]...`, repeatable and a `-K` line, ADR-0101 decision 3's grammar (head split at the first `:`), help category `testing` only, `IsInShortList: false`, not secret; parse refusals exit 2 (`FailedInit`) as `surl: option --seed: <reason>` (`the item must start with <store>:<operation>`, `'Mail' is not a store name (lower-case letters, digits and single underscores, starting with a letter)`, `the operation name is missing`, and ADR-0101's attribute texts).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. --seed is read from the command line and -K files into SurlCommandLine.Seeds; malformed items exit 2
