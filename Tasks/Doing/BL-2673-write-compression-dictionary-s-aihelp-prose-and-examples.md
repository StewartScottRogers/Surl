---
id: BL-2673
title: Write --compression-dictionary's --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2671]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2673 — Write --compression-dictionary's --aihelp prose and examples

## Goal

`surl --aihelp http` explains `--compression-dictionary`: which files become dictionaries, when `dcb` and `dcz` are answered, and what `Vary` says.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. BL-2671 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl line shown is upstream curl's generic form:

```
curl -H "Available-Dictionary: :<base64 sha-256>:" -H "Accept-Encoding: dcz" -o page.dcz ...
```

## Acceptance criteria

- [ ] The prose names the option, its grammar, the two codings, the `Vary` value and the identity fallback.
- [ ] One example marks a dictionary and shows the curl line.
- [ ] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
