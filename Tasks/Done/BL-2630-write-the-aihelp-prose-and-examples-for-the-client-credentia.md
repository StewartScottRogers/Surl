---
id: BL-2630
title: Write the --aihelp prose and examples for the client credentials token endpoint
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2627]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Auth.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Auth.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2630 — Write the --aihelp prose and examples for the client credentials token endpoint

## Goal

`surl --aihelp auth` (and the topic ADR-0211 names, if it differs) explains the token endpoint: getting a token with the client credentials grant, calling the API with it, and seeing it expire.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 16. BL-2627 added the options. If ADR-0211 decided that the provider gets its own `--aihelp` topic, that topic's addition belongs here. It also means touching `AiHelpTopics.cs`, `HelpCategories.cs` and `AiHelpTextTests.cs`; note it in Notes before starting, because they are shared files.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl lines shown are upstream curl's generic options:

```
curl -u app:s3cret -d grant_type=client_credentials https://.../token
curl --oauth2-bearer <token> https://.../hello.txt
```

## Acceptance criteria

- [x] The prose names each option, the default path and lifetime, the error answers, and the `oauth2` store's operations.
- [x] One example serves a token endpoint and shows the two curl lines above.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: topic `auth` (no new protocol topic); the example uses `--oauth2-allow-http` only if its listener is plain, else TLS options; prose names `--oauth2-allow-http` and the fixed error answers.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Auth topic prose and token endpoint example added; tests and coverage green
