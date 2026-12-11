---
id: BL-2782
title: Prove WebSocket over HTTP/2 and HTTP/3 through Surl.Api and start_server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2781, BL-2769]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerTests.WebSocketExtendedConnect.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2782 — Prove WebSocket over HTTP/2 and HTTP/3 through Surl.Api and start_server

## Goal

The composition routes a `ws`/`wss` listen URL, and an HTTP/3 listen URL, to the HTTP/2 and HTTP/3 WebSocket paths as ADR-0227 decides, with any opt-in ADR-0227 names. Tests prove each host reaches them.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 7. ADR-0227 (BL-2778) decides the routing. BL-2780 and BL-2781 built the server side. BL-2769 added the WebSocket members to `SurlServerOptions`. If ADR-0227 adds an opt-in, add its option, `SurlServerOptions` member and `CLAUDE.md` lines here, and put the touched files in this task's touches before starting.

## Acceptance criteria

- [ ] A test in `SurlServerTests.WebSocketExtendedConnect.cs` opens a WebSocket by HTTP/2 extended CONNECT through the fake listener and echoes a message.
- [ ] A test in `StartServerToolTests.cs` starts a `ws://` server, opens the WebSocket over HTTP/2 prior knowledge, and `get_exchanges` shows it.
- [ ] HTTP/1.1 `Upgrade` still works on the same listen URL (a test).
- [ ] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` describes the routing.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
