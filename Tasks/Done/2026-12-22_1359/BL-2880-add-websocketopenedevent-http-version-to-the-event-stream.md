---
id: BL-2880
title: Add WebSocketOpenedEvent (HTTP version) to the event stream
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2778]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests, Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2880 — Add WebSocketOpenedEvent (HTTP version) to the event stream

## Goal

A new event kind, `WebSocketOpenedEvent` (`HttpVersion` `1.1`, `2` or `3`, the path, the chosen subprotocol or none, the account), reaches `Surl.Api`, `Surl.Mcp` and the control endpoint, so a test sees which HTTP version a WebSocket was opened on.

## Context

ADR-0227 decision 4 and ADR-0171 (the route a new event kind takes). Published for every WebSocket open, HTTP/1.1 included; BL-2780 and BL-2781 publish it (and the HTTP/1.1 path in `Surl.Protocol.Ws`, in BL-2780). Same shape as BL-2876. Oracle: none; this is Surl's own observation contract.

## Acceptance criteria

- [x] The record, its `SurlEventKind` member and its host output exist, and the ADR-0171 guard tests in `Surl.Protocol.Abstractions.UnitTests`, `Surl.Api.UnitTests`, `Surl.Mcp.UnitTests` and `Surl.Control.UnitTests` pass with it (tests).
- [x] It is queryable by kind and filterable through the three hosts (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass and the touched libraries stay at 100% line and branch coverage.

## Notes

WebSocketOpenedEvent(ExchangeId, Scheme, Account, HttpVersion, Path, Subprotocol); kind web_socket_opened; SurlEventKind.WebSocketOpened; control JSON gains http_version (path and subprotocol members already existed). Modelled on BL-2876. Publishing is BL-2780 and BL-2781.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. WebSocketOpenedEvent (HttpVersion, Path, Subprotocol, Account) reaches Surl.Api, Surl.Mcp and the control endpoint
