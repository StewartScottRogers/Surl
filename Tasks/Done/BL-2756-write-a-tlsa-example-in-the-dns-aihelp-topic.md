---
id: BL-2756
title: Write a TLSA example in the dns --aihelp topic
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2754, BL-2736]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Dns.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Dns.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2756 — Write a TLSA example in the dns --aihelp topic

## Goal

`surl --aihelp dns` names TLSA among the record types a zone file takes by name, with one example: a zone holding `_443._tcp.www IN TLSA 3 1 1 <hex>` served by `surl`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 19. BL-2754 added the type.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Upstream curl has no DNS query client, so the example shows `surl`'s start and the zone line, as the topic's other examples do. This task depends on BL-2736 only because both edit the dns topic's files.

## Acceptance criteria

- [x] The dns prose lists TLSA with the record types taken by name.
- [x] One example loads a TLSA zone.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. dns --aihelp topic lists the zone record types incl. TLSA and has a TLSA zone example
