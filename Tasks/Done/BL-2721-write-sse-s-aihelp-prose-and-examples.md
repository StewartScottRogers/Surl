---
id: BL-2721
title: Write --sse's --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2718, BL-2719]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2721 — Write --sse's --aihelp prose and examples

## Goal

`surl --aihelp http` explains `--sse`:
- the event file format;
- `retry`;
- `Last-Event-ID` resumption;
- the `204` end;
- the `sse` store's `add_event` and `end_stream`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12. BL-2718 added the option and BL-2719 the store.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl line shown is upstream curl's `curl -N http://.../events`, and `-H "Last-Event-ID: 1"` for a resume.

## Acceptance criteria

- [x] The prose names the option, the file format, the resume and end rules, and the store operations.
- [x] One example serves a stream and shows the curl lines.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0220 decided: prose names --sse <path>=<file>, the file format (decision 2), retry as a file line, Last-Event-ID resume, the 204 rule, open streams, and the store's operations; the curl lines are 'curl -N URL' and '-H "Last-Event-ID: 1"'. Criteria stand.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Wrote --sse prose (option, file format, retry, Last-Event-ID, 204, store ops) and two examples; Cli.Help 100% line/branch
