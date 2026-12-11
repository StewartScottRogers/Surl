---
id: BL-2570
title: Remove CommandLineParseResult's HelpSubject and AiHelpTopic now that Request carries them
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/CommandLineParseResult.cs, Application/Surl.Cli.UnitLibrary/CommandLineOutcome.cs, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2570 — Remove CommandLineParseResult's HelpSubject and AiHelpTopic now that Request carries them

## Goal

`CommandLineParseResult` carries the help subject and aihelp topic only through `Request`, with no duplicate properties.

## Context

BL-2560 (C7) added `CommandLineRequest` and `CommandLineParseResult.Request`, and the hosts now read `Request`. BL-2561 (C8) left the older `HelpSubject` and `AiHelpTopic` properties in place because about a dozen assertions in `Surl.Cli.UnitTests` still read them; no production code reads them any more (only crefs in `CommandLineOutcome.cs`). CLAUDE.md: delete any member left without a caller. ADR-0206.

## Acceptance criteria

- [x] `CommandLineParseResult` has no `HelpSubject` or `AiHelpTopic` property; tests assert on `Request.Subject` instead, and the crefs in `CommandLineOutcome.cs` point at `CommandLineRequest`.
- [x] The help and aihelp outputs are byte-identical to `Z:\repos\Surl.lanes\split-oracle\before\` (Capture-SplitOracle.ps1), and `Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary` reports 0 failing members.

## Notes

CommandLineParseResult now stores Request directly (constructor takes the subject); HelpSubject and AiHelpTopic are gone, tests assert on Request, and the crefs point at CommandLineRequest.Subject. Oracle: split-oracle after-2570 is byte-identical to before (57 files, 0 diffs, Release --no-incremental build). Measure-CodeQuality -Library Surl.Cli.UnitLibrary: 0 failing member(s).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Subagent started 17:41:18.
- 2026-12-10: Doing -> Done. CommandLineParseResult carries the help subject and aihelp topic only through Request; oracle byte-identical, 0 failing members
