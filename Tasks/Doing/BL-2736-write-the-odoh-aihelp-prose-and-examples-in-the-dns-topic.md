---
id: BL-2736
title: Write the ODoH --aihelp prose and examples in the dns topic
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2734]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Dns.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Dns.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2736 — Write the ODoH --aihelp prose and examples in the dns topic

## Goal

`surl --aihelp dns` explains the ODoH target and proxy:
- the options and the configs path;
- the target and proxy paths;
- which targets the proxy may reach;
- where the key comes from.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. BL-2734 added the options.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Upstream curl has no ODoH client, so an example's curl line is upstream curl fetching the configs (`curl http://127.0.0.1:8080/.well-known/odohconfigs`), never the Curl port's `--odoh-*`. The prose may say that the Curl port's client speaks to it, as ADR-0083 decision 8 phrases it.

## Acceptance criteria

- [ ] The prose names the five options, the three paths (`/.well-known/odohconfigs`, `/dns-query`, `/odoh-proxy`), that the well-known path is a convention RFC 9230 does not define, the loopback limit and `--proxy-allow-origin`, and the key source (file, seed, random).
- [ ] One example starts the target and proxy and fetches the configs with upstream curl.
- [ ] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 names the options, paths and limits; criterion adjusted.
- 2026-12-12: Backlog -> Doing.
