---
id: BL-2193
title: Bound the write of the WebSocket CLOSE 1009 by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-12-02
---
# BL-2193 — Bound the write of the WebSocket CLOSE 1009 by one second

## Goal

The `ws` and `wss` server gives up on a `CLOSE` 1009 (frame or message too long) and its completion of writes one second after the violation, and then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WebSocketExchange.cs`, `CloseAsync` writes the close frame and completes writes under `context.CancellationToken`. The 1001 close (`TryWriteGoingAwayCloseAsync`, `LimitCloseWriteDeadline`) and the upgrade refusals are already bounded. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the `CLOSE` and the completion of writes (cut the wait off too: a TLS close_notify takes no token). As amendment 3 says for a linger, the lingering close follows only a `CLOSE` written in time. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a frame past `--max-message` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same when the write that never completes is a data frame queued ahead of the `CLOSE`, or Notes records why no write can be queued ahead.
- [x] A test shows no linger follows a missed deadline.
- [x] The existing close tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Http/Surl.Protocol.Ws.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Deferred. Split into BL-2215, BL-2216 (timed out at the run's time limit)
- 2026-12-02: Deferred -> Done. Closed by its parts, all Done: BL-2215, BL-2216
