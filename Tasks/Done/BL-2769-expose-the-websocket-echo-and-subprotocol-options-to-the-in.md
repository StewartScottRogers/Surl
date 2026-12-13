---
id: BL-2769
title: Expose the WebSocket echo and subprotocol options to the in-process hosts
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2768]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.WebSocket.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2769 — Expose the WebSocket echo and subprotocol options to the in-process hosts

## Goal

`SurlServerOptions` gains the WebSocket members ADR-0225 names: echo (`--ws-echo`, which Surl.Api lacks today) and the subprotocols. An agent sets the same through `start_server`'s `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21 ("Surl.Api 0.1.18 has no WebSocket member"; the agent twin sees "the 101 naming no subprotocol"). BL-2768 added the option, and `--ws-echo` already exists in `Surl.Cli`.

## Acceptance criteria

- [x] The members exist with XML doc comments, each composed as its option (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.WebSocket.cs` opens `ws://` through the fake listener with `graphql-transport-ws`, gets `connection_ack` and a `next` per `subscribe`, and a second test checks echo.
- [x] A test in `StartServerToolTests.cs` starts with the subprotocol option in `arguments`, and `get_exchanges` shows the `101` naming it.
- [x] `Application/Surl.Api/CLAUDE.md` names the members.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

ADR-0225 decision 6: the members are `WebSocketEcho` (bool), `WebSocketSubprotocols` (`IReadOnlyList<string>`, empty by default) and `RequireWebSocketSubprotocol` (bool); `SurlServerArguments` renders them as `--ws-echo`, `--ws-subprotocol` and `--ws-subprotocol-required`. Update the three lists if `SurlServerOptions` has a completeness test.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. SurlServerOptions.WebSocketEcho, WebSocketSubprotocols and RequireWebSocketSubprotocol compose --ws-echo, --ws-subprotocol and --ws-subprotocol-required for Surl.Api and Surl.Mcp
