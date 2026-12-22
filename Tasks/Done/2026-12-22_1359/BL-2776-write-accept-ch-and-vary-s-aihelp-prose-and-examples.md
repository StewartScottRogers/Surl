---
id: BL-2776
title: Write --accept-ch and --vary's --aihelp prose and examples
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2774, BL-2728]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2776 — Write --accept-ch and --vary's --aihelp prose and examples

## Goal

`surl --aihelp http` explains `--accept-ch` and `--vary`:
- the three options and their grammar (`--accept-ch`, `--critical-ch`, `--vary`);
- the fallback (the path's own file; first matching rule wins) and the missing-file `404`;
- that `Vary` names every field a rule reads and merges into an existing one, and that `Accept-CH` is sent over `http` as well as `https`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22. BL-2774 added the options.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl line is upstream curl's `curl -H "Sec-CH-UA-Mobile: ?1" http://...`. This task depends on BL-2728 only because both edit the http topic's files.

## Acceptance criteria

- [x] The prose names the options, the rule grammar, the fallback and `Vary`.
- [x] One example serves a different file to a mobile hint.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

One `http` paragraph in AiHelpProse.Http.cs and one Serving example (mobile hint serves mobile.html); pinned in AiHelpExamplesTests. Measure-CodeQuality -Library Surl.Cli.Help.UnitLibrary: 0 failing members.

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by BL-2772 (ADR-0226): argument names and defaults are in decision 12.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl --aihelp http now explains --accept-ch, --critical-ch and --vary with a mobile-hint example
