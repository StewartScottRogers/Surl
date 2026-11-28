---
id: BL-2140
title: Bound the write of every NATS limit error by its deadline
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2138]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2140 — Bound the write of every NATS limit error by its deadline

## Goal

Every `-ERR` the `nats` and `natss` server sends before closing for a limit is given up on at its deadline (one second under ADR-0006 section 5; the slow consumer's as BL-2138 decides), and the connection then closes gracefully. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2143 re-states NFR-017.

## Context

Found while working BL-2120 (2026-11-28). In `Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary/NatsServerConnection.cs`, a `NatsProtocolViolationException` (`Maximum Control Line Exceeded`, `Maximum Payload Violation`, `Authentication Timeout`, the resource limit and the other violations) is enqueued on the outbox and written under `context.CancellationToken`; `AnswerTlsTimeoutAsync` writes the same way. A peer that stops reading holds the connection until the idle timeout. The deadline runs on `context.TimeProvider` from the violation and covers the bytes queued ahead of the `-ERR`, the `-ERR` and the completion of writes; applying it to every violation is the simplest form. The slow consumer's path (`CutOffSlowConsumerAsync`, `NatsServerOptions.SlowConsumerErrorTimeout`) takes the number the BL-2138 amendment of ADR-0006 states. The connection-limit refusal is already bounded by `ServingEngine`. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a payload violation ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection.
- [x] A test shows the same for the `Authentication Timeout` answer, on both the plain and the TLS-wait path.
- [x] A test pins the slow consumer's deadline at the value the amendment states.
- [x] The existing violation tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Built to ADR-0006 amendment 3; no new decision record. Done in the session without subagents (one library, one rule).
- The deadline applies to every `-ERR` that closes the connection: all violations, `Stale Connection`, `Slow Consumer`, and the two `natss` pre-TLS errors (`Authorization Timeout`, `Secure Connection - TLS Required`). One rule is the simplest form, and each could otherwise hold the connection. The `-ERR`s that keep the connection are unchanged.
- `NatsServerOptions.SlowConsumerErrorTimeout` (5 s) is renamed `ClosingErrorWriteDeadline` (1 s): one name for the one deadline.
- Completing the writes is inside the deadline and its wait is cut off too, because a TLS close_notify takes no token.
- The deadline stays linked to the exchange's token, as the slow consumer's was: an exchange cancelled during that second ends at once.
- The slow consumer's log note is now `Writing the slow consumer's -ERR and completing the writes failed (<exception>).` for a failed transport, and the shared missed-deadline note for a stuck one.
- Tests: `NatsServerConnectionTests.ClosingDeadline.cs` and three added or renamed in `.Routing.cs`. 247 NATS tests pass, 15 repeated runs; `Measure-CodeQuality.ps1` on the library: 0 failing members; solution build 0 warnings, fast tests no failures, format clean.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. Every -ERR the nats and natss server closes a connection after is given up on one second after it, without an abort
