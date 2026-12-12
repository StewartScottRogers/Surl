---
id: BL-2765
title: Answer graphql-transport-ws on the WebSocket server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2764]
touches: [Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2765 — Answer graphql-transport-ws on the WebSocket server

## Goal

When a client chooses `graphql-transport-ws`, the WebSocket server answers its opening messages and sends the events ADR-0225 names, through the subprotocol seam BL-2764 built.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. ADR-0225 (BL-2763) decides: this handler is its own library, `Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary` (use the new-project skill), referencing Abstractions, `Surl.WebSocket` and `Surl.MessageBus` only; add its ADR-0002 table row and its `ProtocolIsolationTests` entry in the same diff (Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs). Its events come from the shared message bus (ADR-0225 decision 4); read the specification text first and correct ADR-0225's Log where it differs.

Oracle: specification: graphql-ws's `PROTOCOL.md` (github.com/enisdenjo/graphql-ws): `connection_init` and `connection_ack`, `ping` and `pong`, `subscribe` with an `id`, `next`, `error`, `complete`, and close codes 4400 (bad request), 4401 (unauthorized), 4408 (connection initialisation timeout), 4409 (subscriber already exists) and 4429 (too many initialisation requests). Test messages are written from that document. Message content is never judged by a client's output.

## Acceptance criteria

- [x] `connection_init` gets `connection_ack`; each `subscribe` gets the events ADR-0225 names as `next` messages with its `id`, then `complete` (tests).
- [x] A `subscribe` before `connection_ack` closes with 4401, a duplicate `id` with 4409, a second `connection_init` with 4429, and a missing `connection_init` past the timeout on the injected clock with 4408 (tests).
- [x] Each message received and sent is published on the event stream as ADR-0225 names it (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built from graphql-ws PROTOCOL.md, not ADR-0225's first text: a `subscription` operation streams (no `complete` from the server, as the text says); `query` and `mutation` answer the retained message then `complete`. Coverage measured 2026-12-12: library 100% line, 100% branch; `Surl.Protocol.Ws` stays 100/100. Seam gained `Close`, session disposal and a write gate (ADR-0225 Log). Registration in composition and the option are BL-2768.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. graphql-transport-ws answered from the shared message bus; library 100% line and branch
