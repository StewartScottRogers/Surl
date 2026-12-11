---
id: BL-2561
title: Move the help files and tests to Surl.Cli.Help
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2560]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Console, Application/Surl.Console.UnitTests, Application/Surl.Mcp.UnitLibrary, CLAUDE.md]
requirement: none
created: 2026-12-10
completed:
---
# BL-2561 — Move the help files and tests to Surl.Cli.Help

## Goal

The help files and their tests live in Surl.Cli.Help, which Console and Mcp.UnitLibrary reference, and root CLAUDE.md names the new project.

## Context

Plan C8 (section 3), S2 in section 2.2. Moves AiHelpText, AiHelpProse.*, AiHelpExamples.*, AiHelpExample, AiHelpExamplePrecondition, AiHelpTopic, AiHelpTopics, HelpText, HelpLayout, HelpAnswer, ManualText.*, ExitCodeGuidance, ExitCodeGuidanceTable, VersionText. OptionHelp and HelpCategories stay in Cli. AiHelpFactsTests, AiHelpTextTests, ManualTextTests and HelpTextTests keep their names so the test names in root CLAUDE.md stay true; the project named in its `--aihelp` convention changes in this task. Effect: a help edit rebuilds Help, Console and Mcp only, not Composition, Stores, Api or Control. Cannot run beside C4 (Mcp.UnitLibrary) or C9 (root CLAUDE.md). Depends on BL-2560.

## Acceptance criteria

- [ ] The listed files and their tests are in Surl.Cli.Help; Console and Mcp.UnitLibrary reference it; Cli does not.
- [ ] Output of `surl --help all`, `--aihelp all`, `--manual`, `--version` and the MCP aihelp resource is byte-identical before and after, and the aihelp completeness tests pass.
- [ ] Root CLAUDE.md's `--aihelp` convention names the new project, and the test names it cites still exist.
- [ ] The AOT publish of Surl.Console succeeds, and a help-only edit no longer rebuilds Composition, shown with `Get-AffectedProjects.ps1` output recorded in Notes.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and `Measure-CodeQuality.ps1 -Library` for Surl.Cli.Help.UnitLibrary and Surl.Cli.UnitLibrary (full assembly names) shows 100% line and branch coverage, complexity 10 or under, CRAP 30 or under; `ProtocolIsolationTests` pass.
- [ ] The `Application/Surl.Cli.*`, `Application/Surl.Console*` and `Application/Surl.Mcp.UnitLibrary` lines are removed from Tasks/Freeze.md.

## Notes

Freeze area: `Application/Surl.Cli.*`, `Application/Surl.Console*`, `Application/Surl.Mcp.UnitLibrary` (last task of the Cli chain; it thaws the area).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
