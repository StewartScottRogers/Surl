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
completed: 2026-11-28
---
# BL-2182 — Bound the write of every AMQP 0-9-1 limit connection.close by one second

## Goal

Every AMQP 0-9-1 `connection.close` sent for a limit is written, with everything queued ahead of it, within one second of the violation or given up on, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary`, a limit's close (`FRAME_ERROR`, `RESOURCE_ERROR`) goes through `CloseAsync` (`Amqp0BrokerConnection.Opened.cs`), which after `open-ok` only queues it; the outbound queue is drained by `WriteOutboundAsync` under `context.CancellationToken`, and `CloseOkWait` bounds only the read of `close-ok`. The forced close (`WriteForcedCloseAsync`) is already bounded. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the close and the completion of writes (cut the wait off too: a TLS close_notify takes no token). Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a malformed or oversize frame ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same for a `RESOURCE_ERROR` close with a delivery stalled ahead of it in the outbound queue.
- [x] The existing close tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Plan: ADR-0006 amendment 3 already decides the behaviour, so no new ADR. `Amqp0BrokerConnection.CloseDeadline.cs` holds the deadline: at it, `writingCancellation` cuts off the write in progress (outbound pump, a pre-`open-ok` direct write or the completion of writes) and the log notes `The writes did not end within the connection.close's 1-second write deadline.`
- The stalled-write tests timed out on the unchanged code, so the defect was real.
- Choice: the deadline applies to every `connection.close` sent through `CloseAsync` (403, 530 and the rest too), not only 501 and 506: the simplest form, as BL-2141 did for STOMP. The forced close 320 keeps its own, unchanged.
- Choice: one timer serves the write deadline and the wait for `close-ok` (both one second); the wait now counts from the violation, not from the end of a pre-`open-ok` write.
- Choice: the broker now completes the writes itself once the close has ended in time. When the close was written and no `close-ok` came, the deadline has passed and the broker may not half-close earlier (it can still owe a `close-ok`), so the completion is left to the connection's disposal, which `StreamConnection` bounds at one more second; no note, since nothing queued was given up. An `IOException` from the completion is noted, not thrown, as disposal ignored it before.
- `ServeAsync_NoCloseOkWithinOneSecond_EndsTheConnection` now waits for the written close before advancing its clock; its bytes and assertion are unchanged.
- Verified: `Amqp0BrokerConnectionTests.CloseDeadline.cs`; after the review's changes, build clean with `-warnaserror`, format check clean, fast tests 31113 passed, 3 skipped, 0 failed (AMQP 0-9-1 439 of 439); `Measure-CodeQuality.ps1` for the library 100% line and branch, 0 failing members. No conformance run: upstream curl does not speak AMQP. `surl --aihelp` says nothing about this close, so no help change.
- Code review found no blocking defect. Taken: the note's wording and a test for `close-ok` arriving while the close is stalled. Filed BL-2196 for an older defect it found (a failed heartbeat write skips teardown).

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Every AMQP 0-9-1 connection.close the broker sends is written, or given up on, within one second on the exchange's TimeProvider, then the connection ends without an abort.
