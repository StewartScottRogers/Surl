---
id: BL-2195
title: Bound the write of every Socket.IO limit refusal by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-12-02
---
# BL-2195 — Bound the write of every Socket.IO limit refusal by one second

## Goal

Every Socket.IO refusal for a limit, the WebSocket closes and the polling 413, is given up on one second after the violation, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary`: (1) `SocketIoWebSocketTransport.CarryAsync` awaits the outbox writer, which writes under `context.CancellationToken`, and `WriteCloseAsync` then writes `CLOSE`, completes and lingers under the same token (slow consumer, oversize, ping and connect timeout). `SayFarewellAsync` is already bounded. (2) `SocketIoPollingAnswerer.AnswerEnd` answers 413 with `answers.Empty`, whose `IsRefusal` is false, so `Http1AnswerWriter` (`Surl.HttpServing`) gives it no deadline. Marked a refusal, the 413 must keep today's bytes and closing behaviour; do not change other `answers.Empty` callers. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the refusal and the completion of writes (cut the wait off too: a TLS close_notify takes no token). The linger follows only a close written in time. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an oversize WebSocket message ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] Tests show the same for the slow consumer (the stalled write queued ahead in the outbox), the ping timeout and the connect timeout.
- [x] A test shows the same for the polling 413.
- [x] The existing close and 413 tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Deferred. Split into BL-2212, BL-2213, BL-2214 (timed out at the run's time limit)
- 2026-12-02: Deferred -> Done. Closed by its parts, all Done: BL-2212, BL-2213, BL-2214
