---
id: BL-2141
title: Bound the write of every STOMP limit error by its deadline
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2138]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2141 — Bound the write of every STOMP limit error by its deadline

## Goal

Every `ERROR` frame the `stomp` and `stomps` broker sends before closing for a limit is given up on at its deadline (one second under ADR-0006 section 5; the slow consumer's as BL-2138 decides), and the connection then closes gracefully. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2143 re-states NFR-017.

## Context

Found while working BL-2120 (2026-11-28). In `Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary/StompServerConnection.cs`, a `StompProtocolViolationException` (`Header line too long`, `Frame too large`, too many headers, `Resource limit exceeded` and the other violations) is written directly under `context.CancellationToken` while connecting, and enqueued on the outbox afterwards, which is written under the same token. A peer that stops reading holds the connection until the idle timeout. The deadline runs on `context.TimeProvider` from the violation and covers the bytes queued ahead of the `ERROR`, the `ERROR` and the completion of writes; applying it to every violation is the simplest form. The slow consumer's path (`CutOffSlowConsumerAsync`, `StompServerOptions.SlowConsumerErrorTimeout`) takes the number the BL-2138 amendment of ADR-0006 states. `Linger` stays. The connection-limit refusal is already bounded by `ServingEngine`. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a violation before `CONNECTED` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection.
- [x] A test shows the same for a `Frame too large` after `CONNECTED`.
- [x] A test pins the slow consumer's deadline at the value the amendment states.
- [x] The existing violation tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Plan: ADR-0006 amendment 3 already decides the behaviour, so no new ADR. `StompServerConnection.CloseAfterErrorAsync` bounds the write and the completion of writes for all three ERROR paths (before CONNECTED, after it through the outbox, the slow consumer's); a violation after CONNECTED also cancels the outbox's writer at the deadline.
- `StompServerOptions.SlowConsumerErrorTimeout` (5 s) became `ErrorWriteDeadline` (1 s): one number now covers every ERROR, so the old name said less than it does.
- Choice: the exchange's cancellation (shutdown or a limit's) still ends the ERROR write at once, as before; the task asks only for the deadline, and ADR-0059 lets a server write a farewell but does not require it.
- A slow consumer's ERROR that fails with `IOException` is now followed by no linger, since the linger follows only a written ERROR.
- `StompTestSession` now defaults to a clock whose timers never fire, so a loaded CI machine cannot make an existing test's ERROR miss the real one-second deadline; `StompFrameFaultsTests` changed to match.
- Verified: `StompServerConnectionTests.ErrorWriteDeadline.cs` (criteria 1 to 3); STOMP tests 216 of 216; fast tests 30985 passed, 3 skipped; format check clean; `Measure-CodeQuality.ps1` for the STOMP library 100% line and branch, 0 failing members. Code review found no defects. No conformance run: upstream curl does not speak STOMP.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Every STOMP ERROR sent at a limit is given up on after one second on the exchange's TimeProvider, then the connection closes without an abort or a linger.
