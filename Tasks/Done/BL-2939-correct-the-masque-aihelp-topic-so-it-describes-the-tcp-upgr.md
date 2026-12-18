---
id: BL-2939
title: Correct the masque --aihelp topic so it describes the TCP Upgrade path as well as HTTP/3
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Masque.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Masque.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpExamplesTests.cs]
requirement: FR-091
created: 2026-12-17
completed: 2026-12-17
---
# BL-2939 — Correct the masque --aihelp topic so it describes the TCP Upgrade path as well as HTTP/3

## Goal

`surl --aihelp masque` describes the proxy as serving HTTP/3 clients over QUIC and clients that send an HTTP/1.1 Upgrade over TLS on TCP, with the right refusal for each.

## Context

`Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Masque.cs`: the first paragraph says "for HTTP/3 clients"; the second says `405` with `allow: CONNECT` and describes only extended `CONNECT`, while the fifth paragraph describes the TCP path. On TCP a `GET` with `Upgrade: connect-udp` or `connect-ip` gets `101 Switching Protocols`, and another method gets `405` with `allow: GET` (confirm in `Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueUpgradeExchange.cs`, its `405` handling near line 215, and in its unit tests, before writing). RFC 9298 section 3.3 is the Upgrade form. The extended topic is judged by specification, not upstream curl (ADR-0083); no curl measurement is needed. Root `CLAUDE.md` requires an `AiHelpProse` paragraph or `AiHelpExamples` entry and what it describes to change in the same diff; `AiHelpExamples.Masque.cs` is in `Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/`.

## Acceptance criteria

- [x] The topic's paragraphs name both transports, give the HTTP/3 refusals (`405` with `allow: CONNECT`) and the TCP ones (`101`, and `405` with `allow: GET`) separately, and contain no sentence contradicting the TCP paragraph.
- [x] `AiHelpExamples.Masque.cs` shows or is consistent with the TCP form where it shows the transport; `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` still passes.
- [x] A test in `AiHelpTextTests` pins that the masque topic mentions `Upgrade` and both `allow:` values.
- [x] `dotnet build -warnaserror` of `Surl.Cli.Help.UnitLibrary` is clean and `dotnet test Application/Surl.Cli.Help.UnitTests --filter "TestCategory!=Integration"` and the `Surl.Console.UnitTests` aihelp tests pass; coverage of changed lines is 100%.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. masque --aihelp topic now names both transports with separate HTTP/3 and TCP Upgrade refusals; test pins it
