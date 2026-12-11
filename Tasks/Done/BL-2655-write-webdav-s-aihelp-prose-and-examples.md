---
id: BL-2655
title: Write --webdav's --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2653]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2655 — Write --webdav's --aihelp prose and examples

## Goal

`surl --aihelp http` (or the topic ADR-0213 names) explains `--webdav`'s read-only `PROPFIND`: the properties it gives, the `Depth` values it takes, and the `403` for `infinity`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 14. BL-2653 added the option. If ADR-0213 gave WebDAV its own topic, add it here with `AiHelpTopics.cs`, `HelpCategories.cs` and `AiHelpTextTests.cs`; say so in Notes first.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl line shown is upstream curl's `curl -X PROPFIND -H "Depth: 1" http://127.0.0.1:<port>/`.

## Acceptance criteria

- [x] The prose names the option, the properties, the `Depth` values and the `OPTIONS` answer.
- [x] One example serves WebDAV and shows the `curl -X PROPFIND` line.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; 
o new topic: the prose and the example go in the http topic; the testing topic names the webdav store's operations (after BL-2786).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. --webdav's read-only PROPFIND is explained in the http topic, with a curl -X PROPFIND example
