---
id: BL-2648
title: Write the --aihelp prose and examples for the OTLP receiver
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2646]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2648 — Write the --aihelp prose and examples for the OTLP receiver

## Goal

`surl --aihelp http` (or the topic ADR-0212 names) explains the receiver: its paths, content types and answers, and how a test reads spans back from the `otlp` store.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23. BL-2646 added the option. If ADR-0212 gave the receiver its own topic, add it here with `AiHelpTopics.cs`, `HelpCategories.cs` and `AiHelpTextTests.cs`; say so in Notes first, as those are shared files.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl line shown is upstream curl's `--json @span.json http://.../v1/traces`.

## Acceptance criteria

- [x] The prose names the option, the three paths, the two content types, the `200`, `400` and `415` answers, and the `otlp` store's read operations.
- [x] One example serves the receiver and shows the `curl --json` export.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.
- [x] The prose goes in the `http` topic (no new topic, so `AiHelpTopics.cs`, `HelpCategories.cs` and the topic list in `AiHelpTextTests` are untouched), names `--otlp-receiver` and `--otlp-path-prefix`, and says a `Retry-After` is a `--route` with `times`.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: the receiver is in the `http` topic, no new topic; options `--otlp-receiver` and `--otlp-path-prefix`.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The http topic of --aihelp explains the OTLP receiver (options, paths, content types, 200/400/415, otlp store reads) and has a serving example with the curl --json export
