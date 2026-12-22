---
id: BL-2881
title: Add the --ws-extended-connect option (h2, h3) and route it
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2778, BL-2769]
touches: [Application/Surl.Cli.UnitLibrary/WebSocketExtendedConnectOptions.cs, Application/Surl.Cli.UnitTests/WebSocketExtendedConnectOptionsTests.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpFacts/AiHelpFacts.WebSocketExtendedConnect.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2881 — Add the --ws-extended-connect option (h2, h3) and route it

## Goal

`--ws-extended-connect <h2|h3>` (repeatable, off by default) is a command-line option, a `-K` line, a `SurlServerOptions.WebSocketExtendedConnect` member and a `start_server` argument, and tells composition to enable the HTTP/2 and HTTP/3 WebSocket paths.

## Context

ADR-0227 decision 3 and 5. Source: Surly bug report 2026-12-10T2320, item 7. `h2` needs a `ws`/`wss` listener; `h3` needs a `ws`/`wss` listener and an `https` listener with `--http3` in the same instance (a usage error names what is missing). Follow BL-2768 and BL-2769 for the shape of `--ws-echo` and `--ws-subprotocol`. An option needs its `OptionArgumentType` and appears on the `websocket` and `http` pages of `--aihelp` (`AiHelpFactsTests`, `AiHelpTextTests`); the prose is BL-2783. Oracle: none (Surl's own option; ADR-0227).

## Acceptance criteria

- [x] The option parses `h2` and `h3`, rejects any other value naming both, and is a usage error without the listeners ADR-0227 decision 3 names (tests).
- [x] The `-K` file takes the line, `SurlServerOptions.WebSocketExtendedConnect` exists and `SurlServerArguments` renders it as the command line does (tests).
- [x] Without the option nothing changes: no setting, `wss` ALPN `http/1.1` only (a test).
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, `dotnet build -warnaserror` is clean, the fast tests pass and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --ws-extended-connect h2/h3 is an option, -K line, SurlServerOptions.WebSocketExtendedConnect and Surl.Api argument; h2 enables the ws HTTP/2 path; Cli, Composition, Api, Mcp libraries 100% line and branch
