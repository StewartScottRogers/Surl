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
completed:
---
# BL-2776 — Write --accept-ch and --vary's --aihelp prose and examples

## Goal

`surl --aihelp http` explains `--accept-ch` and `--vary`:
- the rule grammar;
- the fallback;
- that `Vary` names every field read.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22. BL-2774 added the options.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl line is upstream curl's `curl -H "Sec-CH-UA-Mobile: ?1" http://...`. This task depends on BL-2728 only because both edit the http topic's files.

## Acceptance criteria

- [ ] The prose names the options, the rule grammar, the fallback and `Vary`.
- [ ] One example serves a different file to a mobile hint.
- [ ] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
