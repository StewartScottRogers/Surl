---
id: BL-2194
title: Bound the write of every SignalR WebSocket limit close by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-12-02
---
# BL-2194 — Bound the write of every SignalR WebSocket limit close by one second

## Goal

Every SignalR WebSocket session ended for a limit (slow consumer, handshake or client timeout, oversize message) gives up on its end bytes and completion of writes one second after the violation, and then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRWebSocketTransport.cs`, `WriteEndAsync` sends any end that is not a farewell through `WriteCloseAsync` under the exchange's token, then lingers. The farewell (`SayFarewellAsync`) is already bounded. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the hub close, the `CLOSE` and the completion of writes (cut the wait off too: a TLS close_notify takes no token). The linger follows only a close written in time. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an oversize message ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] Tests show the same for the handshake timeout, the client timeout and the slow consumer, the last with the stalled write queued ahead of the close.
- [x] A test shows no linger follows a missed deadline.
- [x] The existing end tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Deferred. Split into BL-2217, BL-2218 (timed out at the run's time limit)
- 2026-12-02: Deferred -> Done. Closed by its parts, all Done: BL-2217, BL-2218
