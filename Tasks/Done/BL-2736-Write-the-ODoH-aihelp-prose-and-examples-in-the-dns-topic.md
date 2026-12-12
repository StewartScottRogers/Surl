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
completed: 2026-12-12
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

- [x] The prose names the five options, the three paths (`/.well-known/odohconfigs`, `/dns-query`, `/odoh-proxy`), that the well-known path is a convention RFC 9230 does not define, the loopback limit and `--proxy-allow-origin`, and the key source (file, seed, random).
- [x] One example starts the target and proxy and fetches the configs with upstream curl.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

BL-2734 already wrote all of it; BL-2736 added no code. Evidence: the last `DnsAbout` paragraph in `AiHelpProse.Dns.cs` names `--odoh-target`, `--odoh-key`, `--odoh-seed`, `--odoh-proxy`, `--odoh-proxy-insecure`, the paths `/.well-known/odohconfigs` ("a convention: RFC 9230 defines no such path"), `/dns-query` and `/odoh-proxy`, the loopback limit with `--proxy-allow-origin`, and the key from file, seed or random. `AiHelpExamples.Dns.cs` holds the example that starts target and proxy and fetches the configs with `curl -k -o configs.bin https://127.0.0.1:<port>/.well-known/odohconfigs` (the line BL-2806 pinned). Checked against `ObliviousDohComposition` (exit 37 for a bad key file). Measured: Surl.Cli.Help.UnitTests 353 passed; Surl.Console.UnitTests AiHelp filter 106 passed (includes RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows); Surl.Cli.Help.UnitLibrary line 100%, branch 100%, 0 failing, worst CRAP 6.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 names the options, paths and limits; criterion adjusted.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. BL-2734 already wrote the ODoH dns --aihelp prose and runnable example; verified and ticked
