---
id: BL-2683
title: Write the --aihelp prose and examples for the OHTTP relay and gateway
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2681]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2683 — Write the --aihelp prose and examples for the OHTTP relay and gateway

## Goal

`surl --aihelp http` (or the topic ADR-0215 names) explains the OHTTP gateway and relay: their paths, the key configuration, what the relay strips, and that the gateway answers from the same instance.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. BL-2681 added the options. If ADR-0215 gave OHTTP its own topic, add it here with `AiHelpTopics.cs`, `HelpCategories.cs` and `AiHelpTextTests.cs`; say so in Notes first.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Upstream curl cannot encapsulate a request, so the example shows the key configuration fetched with `curl -o keys.bin http://.../<key path>`.

## Acceptance criteria

- [x] The prose names both options, the key configuration path, the media types and the relay's stripping rule.
- [x] One example runs a gateway and a relay and shows the key configuration fetch.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decision 7: no new topic; the prose goes in the http topic and the seed in testing; the example shows curl -o keys.bin on the gateway path.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Prose in the http topic (gateway, relay, key, seed, insecure); 3 examples (gateway+relay with the curl -o keys.bin fetch, seeded gateway, refused key). Surl.Cli.Help.UnitLibrary measured line 100, branch 100.
- 2026-12-12: Doing -> Done. OHTTP gateway and relay prose and 3 examples in the http topic; Cli.Help line 100 branch 100
