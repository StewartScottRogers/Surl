---
id: BL-2182
title: Bound the write of every AMQP 0-9-1 limit connection.close by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2182 — Bound the write of every AMQP 0-9-1 limit connection.close by one second

## Goal

Every AMQP 0-9-1 `connection.close` sent for a limit is written, with everything queued ahead of it, within one second of the violation or given up on, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary`, a limit's close (`FRAME_ERROR`, `RESOURCE_ERROR`) goes through `CloseAsync` (`Amqp0BrokerConnection.Opened.cs`), which after `open-ok` only queues it; the outbound queue is drained by `WriteOutboundAsync` under `context.CancellationToken`, and `CloseOkWait` bounds only the read of `close-ok`. The forced close (`WriteForcedCloseAsync`) is already bounded. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the close and the completion of writes (cut the wait off too: a TLS close_notify takes no token). Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test with a connection whose write never completes shows a malformed or oversize frame ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] A test shows the same for a `RESOURCE_ERROR` close with a delivery stalled ahead of it in the outbound queue.
- [ ] The existing close tests still send the same bytes and close as before.
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
