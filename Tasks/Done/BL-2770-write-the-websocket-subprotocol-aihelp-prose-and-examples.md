---
id: BL-2770
title: Write the WebSocket subprotocol --aihelp prose and examples
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2768]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Websocket.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Websocket.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2770 — Write the WebSocket subprotocol --aihelp prose and examples

## Goal

`surl --aihelp websocket` explains the subprotocol option:
- the three subprotocols and what each answers;
- where their events come from;
- how negotiation picks one;
- its relation to `--ws-echo`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. BL-2768 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl line is upstream curl's handshake: `curl -H "Sec-WebSocket-Protocol: graphql-transport-ws" ws://...`.

## Acceptance criteria

- [x] The websocket prose names the option, the subprotocols, the negotiation rule and the event sources.
- [x] One example serves a subprotocol and shows the curl line.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl --aihelp websocket explains --ws-subprotocol, its three subprotocols, negotiation and bus event sources, with a graphql-transport-ws example
