---
id: BL-2876
title: Add WebSocketSubprotocolEvent to the event stream
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2763]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests, Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2876 — Add WebSocketSubprotocolEvent to the event stream

## Goal

A new event kind, WebSocketSubprotocolEvent, reaches Surl.Api, Surl.Mcp and the control endpoint, so a test sees which subprotocol a WebSocket upgrade chose and each message of its session.

## Context

ADR-0225 decision 5 and ADR-0171 (the route a new event kind takes: SurlEvent, WriteMembers, SurlEventKind, the guard tests). The record has a Kind (Negotiated, ReceivedMessage, SentMessage), the subprotocol name, the offered list (Negotiated only; the chosen name is empty when none), the message type (such as subscribe or SUBSCRIBED), its id and the redacted text. ExchangeId, Scheme and Account are overridden. BL-2764 publishes it.

Oracle: none; this is Surl's own observation contract.

## Acceptance criteria

- [x] The record, its SurlEventKind member and its host output exist, and the ADR-0171 guard tests in Surl.Protocol.Abstractions.UnitTests, Surl.Api.UnitTests, Surl.Mcp.UnitTests and Surl.Control.UnitTests pass with it (tests).
- [x] It is queryable by kind and filterable through the three hosts (tests).
- [x] dotnet build -warnaserror is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

The record names its step `Phase` (not `Kind`): the control JSON's `Choice("Kind")` is the fault kind. Event kind `web_socket_subprotocol`. Fields: ExchangeId, Scheme, Account, Phase, Subprotocol, Offered (Negotiated only), MessageType, MessageId, Text. Coverage 100/100 for Abstractions, Api, Mcp.UnitLibrary, Control.UnitLibrary. BL-2764 publishes it.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. WebSocketSubprotocolEvent (kind web_socket_subprotocol) reaches Surl.Api, Surl.Mcp and the control endpoint
