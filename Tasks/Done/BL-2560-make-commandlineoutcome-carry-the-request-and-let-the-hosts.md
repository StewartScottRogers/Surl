---
id: BL-2560
title: Make CommandLineOutcome carry the request and let the hosts render it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2559, BL-2552]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests, Application/Surl.Console, Application/Surl.Console.UnitTests, Application/Surl.Mcp.UnitLibrary]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2560 — Make CommandLineOutcome carry the request and let the hosts render it

## Goal

CommandLineOutcome carries what was asked (help, aihelp, manual, version) and the hosts render it, so the help files can move without Cli referencing Help.

## Context

Plan C7 (section 3); prerequisite for S2 in section 2.2. Today CommandLineOutcome renders AiHelpText, HelpText, ManualText and VersionText. It must instead carry the request; CommandLineRunner in Surl.Console and AiHelpResourceProvider in Surl.Mcp.UnitLibrary render it. Behaviour-neutral: byte diff of `surl --help all`, `--aihelp all`, `--manual`, `--version` and the MCP aihelp resource. Cannot run beside C4 (BL-2555), both touch Mcp.UnitLibrary. Depends on B2 (BL-2559) and C1 (BL-2552).

## Acceptance criteria

- [x] CommandLineOutcome has no reference to AiHelpText, HelpText, ManualText or VersionText and carries a typed request instead.
- [x] CommandLineRunner (Surl.Console) and AiHelpResourceProvider (Surl.Mcp.UnitLibrary) render the request.
- [x] Output of `surl --help all`, `--aihelp all`, `--manual`, `--version` and the MCP aihelp resource is byte-identical before and after (recorded in Notes).
- [x] Every aihelp completeness test named in root CLAUDE.md passes, including `RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and `Measure-CodeQuality.ps1 -Library` for Surl.Cli.UnitLibrary, Surl.Console and Surl.Mcp.UnitLibrary shows 100% line and branch coverage, CRAP 30 or under, complexity 10 or under.

## Notes

Seam: `CommandLineOutcome` no longer names `HelpText`, `AiHelpText`, `ManualText` or `VersionText`; the new `CommandLineRequest(Kind, Subject)` is exposed as `CommandLineParseResult.Request` and `CommandLineRunner` (Surl.Console) renders from it. `AiHelpResourceProvider` (Surl.Mcp.UnitLibrary) already rendered `AiHelpText` itself and needed no change. Oracle: `Z:\repos\Surl.lanes\split-oracle\after-c7` against `before`, 57 files, SHA-256 identical (Release, --no-incremental). Coverage: Surl.Cli.UnitLibrary and Surl.Console 0 failing members.

Freeze area: `Application/Surl.Cli.*`, `Application/Surl.Console*`, `Application/Surl.Mcp.UnitLibrary` (Tasks/Freeze.md, see BL-2558).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Subagent started work about 16:20 local; integration from 17:00.
- 2026-12-10: Doing -> Done. CommandLineOutcome no longer names the help types; the parse result carries a typed CommandLineRequest and CommandLineRunner renders it, output byte-identical
