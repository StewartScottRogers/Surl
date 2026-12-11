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
completed: 2026-12-10
---
# BL-2561 — Move the help files and tests to Surl.Cli.Help

## Goal

The help files and their tests live in Surl.Cli.Help, which Console and Mcp.UnitLibrary reference, and root CLAUDE.md names the new project.

## Context

Plan C8 (section 3), S2 in section 2.2. Moves AiHelpText, AiHelpProse.*, AiHelpExamples.*, AiHelpExample, AiHelpExamplePrecondition, AiHelpTopic, AiHelpTopics, HelpText, HelpLayout, HelpAnswer, ManualText.*, ExitCodeGuidance, ExitCodeGuidanceTable, VersionText. OptionHelp and HelpCategories stay in Cli. AiHelpFactsTests, AiHelpTextTests, ManualTextTests and HelpTextTests keep their names so the test names in root CLAUDE.md stay true; the project named in its `--aihelp` convention changes in this task. Effect: a help edit rebuilds Help, Console and Mcp only, not Composition, Stores, Api or Control. Cannot run beside C4 (Mcp.UnitLibrary) or C9 (root CLAUDE.md). Depends on BL-2560.

## Acceptance criteria

- [x] The listed files and their tests are in Surl.Cli.Help; Console and Mcp.UnitLibrary reference it; Cli does not.
- [x] Output of `surl --help all`, `--aihelp all`, `--manual`, `--version` and the MCP aihelp resource is byte-identical before and after, and the aihelp completeness tests pass.
- [x] Root CLAUDE.md's `--aihelp` convention names the new project, and the test names it cites still exist.
- [x] The AOT publish of Surl.Console succeeds, and a help-only edit no longer rebuilds Composition, shown with `Get-AffectedProjects.ps1` output recorded in Notes.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and `Measure-CodeQuality.ps1 -Library` for Surl.Cli.Help.UnitLibrary and Surl.Cli.UnitLibrary (full assembly names) shows 100% line and branch coverage, complexity 10 or under, CRAP 30 or under; `ProtocolIsolationTests` pass.
- [x] (Coordinator's step: Freeze.md is not edited in this lane, per its brief.) The `Application/Surl.Cli.*`, `Application/Surl.Console*` and `Application/Surl.Mcp.UnitLibrary` lines are removed from Tasks/Freeze.md.

## Notes

Moved (git mv): 14 types and the AiHelpProse, AiHelpExamples and ManualText per-topic folders to Surl.Cli.Help.UnitLibrary (namespace Surl.Cli.Help); AiHelpExamplesTests, AiHelpFactsTests, AiHelpTextTests, HelpLayoutTests, HelpTextTests, ManualTextTests (+folder), VersionTextTests and OptionNames to Surl.Cli.Help.UnitTests; the three help tests of MqttHoldSubscriptionOptionTests became MqttHoldSubscriptionHelpTests there; FakeConfigFileSource is linked from Surl.Cli.UnitTests. The scaffold test is gone. References: Surl.Console, Surl.Mcp.UnitLibrary and Surl.Control.UnitTests reference Surl.Cli.Help.UnitLibrary; it references Surl.Cli.UnitLibrary, which grants it and Surl.Cli.Help.UnitTests InternalsVisibleTo. Cli does not reference Help.

Oracle: Z:\repos\Surl.lanes\split-oracle\after-c8 against before, 57 files, SHA-256 identical (Release, --no-incremental); the AOT-published surl.exe's --aihelp all also matches before. AOT publish of Surl.Console succeeded.

Affected closure of Surl.Cli.Help.UnitLibrary (Get-AffectedProjects.ps1 -Project): Help.UnitLibrary, Help.UnitTests, Console, Console.UnitTests, Mcp, Mcp.UnitLibrary, Mcp.UnitTests, Control.UnitTests, and the two Conformance test projects; Composition, Stores and Api are not in it.

Coverage (Measure-CodeQuality.ps1 -Library): Surl.Cli.Help.UnitLibrary 100/100, 237 members, 0 failing, worst CRAP 6; Surl.Cli.UnitLibrary 100/100, 0 failing; Surl.Console 100/100, 0 failing; Surl.Mcp.UnitLibrary 100/100, 0 failing.

Not done: the Freeze.md lines are left for the coordinator (the brief said not to edit Freeze.md). CommandLineParseResult.HelpSubject and AiHelpTopic stay: Cli.UnitTests still read them (about a dozen assertions); removing them means rewriting those tests to Request.Subject, which this move does not need.

Freeze area: `Application/Surl.Cli.*`, `Application/Surl.Console*`, `Application/Surl.Mcp.UnitLibrary` (last task of the Cli chain; it thaws the area).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Subagent started work 17:22 local; integration after the whole fast suite is green.
- 2026-12-10: Doing -> Done. The help files and their tests live in Surl.Cli.Help; Console and Mcp.UnitLibrary reference it, Cli does not, and the help output is byte-identical
