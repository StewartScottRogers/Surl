---
id: BL-2783
title: Write WebSocket over HTTP/2 and HTTP/3's --aihelp prose and examples
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2782, BL-2770, BL-2881]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Websocket.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Websocket.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2783 — Write WebSocket over HTTP/2 and HTTP/3's --aihelp prose and examples

## Goal

`surl --aihelp websocket` says that a WebSocket may be opened by HTTP/1.1 `Upgrade`, by HTTP/2 extended CONNECT (RFC 8441) or by HTTP/3 extended CONNECT (RFC 9220). It covers which listen URLs serve each, any opt-in, and that pinned upstream curl 8.21.0 opens WebSocket by HTTP/1.1 only.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. BL-2782 finished the routing.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Upstream curl cannot open WebSocket over HTTP/2, so an example shows the server line and states the client must be one that speaks RFC 8441. It never shows the Curl port as the client, because `ws` is an original scheme. This task depends on BL-2770 only because both edit the websocket topic's files.

## Acceptance criteria

- [x] The websocket prose names the three ways in, the listen URLs and any opt-in.
- [x] One example serves WebSocket with HTTP/2 extended CONNECT enabled.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

ADR-0227 decision 5: the prose names `--ws-extended-connect <h2|h3>` (off by default; `h2` needs a `ws`/`wss` listener, `h3` also an `https --http3` listener), says upstream curl 8.21.0 sends the HTTP/1.1 `Upgrade` even with `--http2` and `--http2-prior-knowledge` (measured 2026-12-12), and names `WebSocketOpenedEvent`.

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by ADR-0227 (BL-2778).
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl --aihelp websocket now explains the three ways in (Upgrade, h2 and h3 extended CONNECT), --ws-extended-connect, upstream curl's HTTP/1.1-only open and WebSocketOpenedEvent, with an h2 example
