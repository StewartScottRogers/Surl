---
id: BL-2901
title: Prove the Surly book's ws-extended-connect-open-a-websocket-over-http2-from-an-agent exchange through surl-mcp with no front fixture
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2782, BL-2881]
touches: [Application/Surl.Mcp.UnitTests/SurlyRecipeWsExtendedConnectTests.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2901 — Prove the Surly book's ws-extended-connect-open-a-websocket-over-http2-from-an-agent exchange through surl-mcp with no front fixture

## Goal

A Surl.Mcp test starts a server with `start_server` alone and opens the Surly recipe's WebSocket by extended CONNECT over HTTP/2 and over HTTP/3, so the recipe can drop its Python HTTP/2 front fixture.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\2026-12-11T1520-Surl-bug-report.md`, row 7 (an addition to row 7 of `Completed/2026-12-10T2320-Surl-bug-report.md`, filed on Surl v0.1.18). The waiting recipe is `Z:\repos\Surly\Book\parts\04-advanced\chapters\01-newer-http\recipes\ws-extended-connect-open-a-websocket-over-http2-from-an-agent` (read `mcp.json`, `open.cs` and `recipe.adoc`; read only, never edit or commit in the Surly repository; its `ws-h2-front.py` is the stand-in this task replaces and is never run, since Surl allows no Python). Row 7's chain is already on the board: ADR-0227 (BL-2778), the HTTP/2 seam (BL-2779), HTTP/2 (BL-2780), HTTP/3 (BL-2781), the option and routing (BL-2881), the Surl.Api and `start_server` proof (BL-2782) and prose (BL-2783). This task waits on BL-2782 and BL-2881, and proves the recipe's own exchange through `start_server`. Expected frames come from RFC 8441, RFC 9220 and RFC 6455, never from the Curl port.

## Acceptance criteria

- [ ] `Application/Surl.Mcp.UnitTests/SurlyRecipeWsExtendedConnectTests.cs` calls `start_server` with the arguments the recipe's `mcp.json` would pass, opens the recipe's WebSocket by extended CONNECT over HTTP/2 (RFC 8441 section 4), sends its message and asserts the answer.
- [ ] The same test class does the same over HTTP/3 (RFC 9220).
- [ ] `get_exchanges` or `wait_for_event` shows the tunnelled WebSocket exchange.
- [ ] Anything the recipe needs that `start_server` cannot express is filed as its own task and named in Notes; no criterion here is weakened to fit.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
