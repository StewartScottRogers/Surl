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
completed: 2026-12-12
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

- [x] The prose names the option, its grammar, the two codings, the `Vary` value and the identity fallback.
- [x] One example marks a dictionary and shows the curl line.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

The full prose and two more examples live in the new `compression` topic (`AiHelpProse.Compression.cs`, `AiHelpExamples.Compression.cs`), which are outside this task's `touches`; the `http` topic got one pointer paragraph. Examples: compression 2 -> 4 (dictionary with match-dest and Cache-Control; seeded dictionary store). Coverage of Surl.Cli.Help.UnitLibrary measured from its own test run: line 100%, branch 100%. Upstream curl 8.21.0 does not speak dcb/dcz; the prose says it takes part by hand with -H and -o and does not decode.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Compression topic documents --compression-dictionary with four examples; http points to it; fast suite green
