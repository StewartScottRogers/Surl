---
id: BL-2229
title: End a Socket.IO polling POST's fault hold on the session's end and pause the POST's idle clock
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests]
requirement: NFR-017
created: 2026-11-29
completed: 2026-12-02
---
# BL-2229 — End a Socket.IO polling POST's fault hold on the session's end and pause the POST's idle clock

## Goal

A fault delay holding a packet of a Socket.IO long-polling `POST` ends when the session ends or the `POST`'s own exchange is cancelled, and pauses that exchange's idle clock while it holds.

## Context

Found in BL-2213, which ends the hold on the session's end for a WebSocket only. `SocketIoSession.FaultHoldToken`
leaves a polling `POST`'s hold on `context.CancellationToken`, the exchange that opened the session, and
`SocketIoFaults.FindAsync` pauses that exchange's `IdleClock`, not the `POST`'s. So a held `POST` outlives its
session, and a `POST` on another connection can be idle-timed-out during a hold, against ADR-0124 decision 4
(idle timeouts do not run during a delay). The `POST`'s `ExchangeContext` is in `SocketIoPollingAnswerer`; it has
to reach the session with the packet. Passing the `POST`'s token without its idle clock would drop a packet whose
delay is longer than `--idle-timeout`. What the `POST` is answered with when the session ends during its hold is
this task's to decide and record. Stand-in: a delay fault no longer outlives the session. Nothing new to seed,
reset or publish.

## Acceptance criteria

- [x] A test shows that the session's end ends a fault delay holding a polled event or CONNECT, and what the held `POST` is answered with; it replaces `Post_UnderADelayRuleWhenTheSessionEnds_IsStillHeldForTheWholeDelay`.
- [x] A test shows that the `POST` exchange's idle clock is paused for the hold and restarted after it.
- [x] A test shows that cancelling the `POST`'s exchange ends its hold.
- [x] The `Faults` paragraph of the library's `CLAUDE.md` states the polling behaviour.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

Decided by Claude under Stewart's delegation: a POST whose hold the session's end cuts short discards the held packet and is answered `ok` (200 text/html), as the packet was received and a WebSocket discards it unanswered too; the session's end reaches the client on its next GET (close packet). The POST's `ExchangeContext` travels with its packets through `AcceptPacketAsync`'s optional `post` parameter, so the hold uses the POST's idle clock and a token linked to the POST's cancellation and the session's ending. No ADR amendment: ADR-0124 decision 4 already says idle timeouts do not run during a delay.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. A Socket.IO polling POST's fault hold ends on the session's end or the POST's cancellation and pauses the POST's own idle clock
