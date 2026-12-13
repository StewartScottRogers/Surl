---
id: BL-2767
title: Answer STOMP v12.stomp on the WebSocket server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2764]
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2767 — Answer STOMP v12.stomp on the WebSocket server

## Goal

When a client chooses `v12.stomp`, the WebSocket server answers its opening messages and sends the events ADR-0225 names, through the subprotocol seam BL-2764 built.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. ADR-0225 (BL-2763) decides: this handler is its own library, `Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary` (use the new-project skill), referencing Abstractions, `Surl.WebSocket` and `Surl.MessageBus` only; add its ADR-0002 table row and its `ProtocolIsolationTests` entry in the same diff (Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs). Its events come from the shared message bus (ADR-0225 decision 4); read the specification text first and correct ADR-0225's Log where it differs.

Oracle: specification: STOMP 1.2 (stomp.github.io/stomp-specification-1.2.html): `CONNECT` or `STOMP` and `CONNECTED` with `version:1.2`, `SUBSCRIBE` with `id` and `destination`, `MESSAGE` with `subscription` and `message-id`, `SEND`, `RECEIPT`, `ERROR`, `DISCONNECT`, NULL-terminated frames. Test messages are written from that document. Message content is never judged by a client's output.

## Acceptance criteria

- [x] `CONNECT` gets `CONNECTED`; `SUBSCRIBE` to a destination gets each message ADR-0225 names as `MESSAGE`; a `SEND` with `receipt` gets `RECEIPT` (tests).
- [x] A frame before `CONNECT` and a malformed frame each get `ERROR` and a close (tests).
- [x] Each message received and sent is published on the event stream as ADR-0225 names it (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built in Surl.WebSocketSubprotocol.Stomp.UnitLibrary (topic destinations; /queue/ is BL-2904). Where it follows the STOMP 1.2 text over ADR-0225 is in the ADR's Log. Measured: 100% line, 100% branch, 123 tests.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. v12.stomp answers CONNECT, SUBSCRIBE, SEND, ACK/NACK, transactions, DISCONNECT and receipts on the shared bus, with heart-beats, as STOMP 1.2 says (Surl.WebSocketSubprotocol.Stomp.UnitLibrary, 100% line and branch)
