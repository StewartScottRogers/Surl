---
id: BL-2558
title: Split AiHelpProse and AiHelpExamples into one file per topic
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2551]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2558 — Split AiHelpProse and AiHelpExamples into one file per topic

## Goal

AiHelpProse and AiHelpExamples are split into one partial file per topic, with output byte-identical.

## Context

Plan B1 (section 3) and N5 (section 2.1). Evidence (section 1.4): AiHelpProse.cs is 508 lines with 50 topics in one initializer and 147 commits in 60 days; AiHelpExamples.cs 44 commits. Split into `AiHelpProse.Amqp1.cs` and so on, one partial per topic with one line per topic in the dictionary, the same pattern as `ComposedStores.Mail.cs`; AiHelpExamples the same way. Behaviour-neutral: the oracle is a byte diff of `surl --help all`, `--aihelp all`, `--manual`, `--version` and the MCP aihelp resource taken before and after, plus every aihelp completeness test named in root CLAUDE.md. Depends on the ADR task BL-2551.

## Acceptance criteria

- [ ] AiHelpProse and AiHelpExamples are one partial file per topic, with one dictionary line per topic.
- [ ] Output of `surl --help all`, `surl --aihelp all`, `surl --manual`, `surl --version` and the MCP aihelp resource is byte-identical before and after (saved diffs recorded in Notes).
- [ ] The aihelp completeness tests pass, including `AiHelpFactsTests`, `AiHelpTextTests` and `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and Surl.Cli fast tests pass; `Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary` shows 100% line and branch coverage.

## Notes

Freeze area: `Application/Surl.Cli.*`, `Application/Surl.Console*`, `Application/Surl.Mcp.UnitLibrary` (Tasks/Freeze.md, allowing BL-2558 to BL-2561 through).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
