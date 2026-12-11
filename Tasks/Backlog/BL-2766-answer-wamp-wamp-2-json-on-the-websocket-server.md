---
id: BL-2766
title: Answer WAMP wamp.2.json on the WebSocket server
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2764]
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2766 — Answer WAMP wamp.2.json on the WebSocket server

## Goal

When a client chooses `wamp.2.json`, the WebSocket server answers its opening messages and sends the events ADR-0225 names, through the subprotocol seam BL-2764 built.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. ADR-0225 (BL-2763) decides where this handler lives (planning: in `Surl.Protocol.Ws`) and where its events come from. If ADR-0225 places it elsewhere, change this task's touches to that project before starting.

Oracle: specification: the WAMP Basic Profile (wamp-proto.org): `HELLO` [1], `WELCOME` [2], `ABORT` [3], `SUBSCRIBE` [32], `SUBSCRIBED` [33], `EVENT` [36], `GOODBYE` [6], as JSON arrays. Test messages are written from that document. Message content is never judged by a client's output.

## Acceptance criteria

- [ ] `HELLO` gets `WELCOME` with a session id from the seeded source; `SUBSCRIBE` gets `SUBSCRIBED` and then each event ADR-0225 names as `EVENT` (tests).
- [ ] A message before `HELLO`, and malformed JSON, each get `ABORT` or the close the profile prescribes, and `GOODBYE` is answered with `GOODBYE` (tests).
- [ ] Each message received and sent is published on the event stream as ADR-0225 names it (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
