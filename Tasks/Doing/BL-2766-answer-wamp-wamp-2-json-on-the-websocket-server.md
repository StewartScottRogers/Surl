---
id: BL-2766
title: Answer WAMP wamp.2.json on the WebSocket server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2764]
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2766 — Answer WAMP wamp.2.json on the WebSocket server

## Goal

When a client chooses `wamp.2.json`, the WebSocket server answers its opening messages and sends the events ADR-0225 names, through the subprotocol seam BL-2764 built.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. ADR-0225 (BL-2763) decides: this handler is its own library, `Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitLibrary` (use the new-project skill), referencing Abstractions, `Surl.WebSocket` and `Surl.MessageBus` only; add its ADR-0002 table row and its `ProtocolIsolationTests` entry in the same diff (Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs). Its events come from the shared message bus (ADR-0225 decision 4); read the specification text first and correct ADR-0225's Log where it differs.

Oracle: specification: the WAMP Basic Profile (wamp-proto.org): `HELLO` [1], `WELCOME` [2], `ABORT` [3], `SUBSCRIBE` [32], `SUBSCRIBED` [33], `EVENT` [36], `GOODBYE` [6], as JSON arrays. Test messages are written from that document. Message content is never judged by a client's output.

## Acceptance criteria

- [ ] `HELLO` gets `WELCOME` with a session id from the seeded source; `SUBSCRIBE` gets `SUBSCRIBED` and then each event ADR-0225 names as `EVENT` (tests).
- [ ] A message before `HELLO`, and malformed JSON, each get `ABORT` or the close the profile prescribes, and `GOODBYE` is answered with `GOODBYE` (tests).
- [ ] Each message received and sent is published on the event stream as ADR-0225 names it (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
