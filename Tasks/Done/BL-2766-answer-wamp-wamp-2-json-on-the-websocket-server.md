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
completed: 2026-12-12
---
# BL-2766 — Answer WAMP wamp.2.json on the WebSocket server

## Goal

When a client chooses `wamp.2.json`, the WebSocket server answers its opening messages and sends the events ADR-0225 names, through the subprotocol seam BL-2764 built.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. ADR-0225 (BL-2763) decides: this handler is its own library, `Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitLibrary` (use the new-project skill), referencing Abstractions, `Surl.WebSocket` and `Surl.MessageBus` only; add its ADR-0002 table row and its `ProtocolIsolationTests` entry in the same diff (Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs). Its events come from the shared message bus (ADR-0225 decision 4); read the specification text first and correct ADR-0225's Log where it differs.

Oracle: specification: the WAMP Basic Profile (wamp-proto.org): `HELLO` [1], `WELCOME` [2], `ABORT` [3], `SUBSCRIBE` [32], `SUBSCRIBED` [33], `EVENT` [36], `GOODBYE` [6], as JSON arrays. Test messages are written from that document. Message content is never judged by a client's output.

## Acceptance criteria

- [x] `HELLO` gets `WELCOME` with a session id from the seeded source; `SUBSCRIBE` gets `SUBSCRIBED` and then each event ADR-0225 names as `EVENT` (tests).
- [x] A message before `HELLO`, and malformed JSON, each get `ABORT` or the close the profile prescribes, and `GOODBYE` is answered with `GOODBYE` (tests).
- [x] Each message received and sent is published on the event stream as ADR-0225 names it (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built `Surl.WebSocketSubprotocol.Wamp.UnitLibrary` (+ `.UnitTests`, 127 tests) from the WAMP Basic Profile text (wamp-proto.org
`rfc/text/basic`). Where it differs from ADR-0225's first text is in that ADR's Log (BL-2766 entry): `REGISTER` is
`not_authorized` and `UNREGISTER` `no_such_registration` (only `CALL` is `no_such_procedure`), protocol errors are `ABORT` then close
1002 (1003 for binary), request ids are not forced sequential, ids come from `[1, 2^53]` via the seeded `IIdentifierRandom` passed to
`WampSubprotocol`'s constructor (the seam's context is unchanged). Coverage measured with Measure-CodeQuality.ps1: 100% line, 100%
branch, 0 failing members. ADR-0002 row and `ProtocolIsolationTests` entries added. Composition and the option are BL-2768.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. wamp.2.json answered as a WAMP Basic Profile broker on the shared message bus (HELLO/WELCOME, SUBSCRIBE/SUBSCRIBED/EVENT, PUBLISH/PUBLISHED, UNSUBSCRIBE, GOODBYE, ABORT, dealer refusals); 100% line and branch
