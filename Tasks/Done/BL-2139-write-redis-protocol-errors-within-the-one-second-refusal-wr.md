---
id: BL-2139
title: Write Redis protocol errors within the one-second refusal write deadline
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2139 — Write Redis protocol errors within the one-second refusal write deadline

## Goal

The `redis` and `rediss` server gives up on a protocol error reply, those for a limit included, one second after it starts writing it, and then closes gracefully (ADR-0006 section 5). This task changes nothing in `Documentation/Product/Requirements.md`; BL-2143 re-states NFR-017.

## Context

Found while working BL-2120 (2026-11-28). In `Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary/RedisServerConnection.cs`, `AnswerAsync`'s `ProtocolError` case (`too big inline request`, `invalid bulk length` and the other replies of ADR-0106 decision 6) calls `RedisReplyWriter.WriteAsync` and `CompleteWritesAsync` under the writer's exchange-long token, so a peer that stops reading holds the connection until the idle timeout. The one second runs on `context.TimeProvider` and covers the wait for the writer's gate (a published message may be mid-write), the write and the half-close. When it passes, the server notes it in the exchange log and ends without aborting. `CommandTooLarge` writes nothing and the connection-limit refusal is already bounded by `ServingEngine`. Stand-in: a test with a stalled client sees the exchange end after one fake second; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a too-long inline line ends the exchange once one second has passed on a fake `TimeProvider`, and not before.
- [x] A test shows the same when the write gate is held by a delivery that never completes.
- [x] Neither case aborts the connection, and the exchange log notes that the error was not written in time.
- [x] The existing protocol error tests still send the same bytes and half-close.
- [x] `dotnet build Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Plan: `RedisServerConnection.AnswerProtocolErrorAsync` starts `RedisServer.ProtocolErrorWriteDeadline`
  (1 s on `context.TimeProvider`) and `RedisReplyWriter.WriteLastReplyAsync` writes the error and
  half-closes under one hold of the gate. Tests: `RedisServerTests` (the two cases the criteria name,
  a half-close that never completes, a limit's cancellation, shutdown, the unsent-message bound and
  published messages) and `RedisReplyWriterTests`.
- Choices, all following existing records, so no new ADR: the deadline is linked to
  `ShutdownToken`, never to the exchange's token (ADR-0059 decision 3, as FTP, SMTP, IMAP and POP3
  do), so an error being written when a limit cancels the exchange keeps its second and shutdown
  cuts it off. The writer closing the connection (32 MiB of unsent messages, or a message cut
  short) still cuts it off with no more bytes (ADR-0106 decision 6).
- The half-close is also waited on with the token (`WaitAsync`), because a TLS `close_notify`
  through `SslStream.ShutdownAsync` takes none.
- The exchange log note "answered the protocol error and closed" is now written after the reply is
  written, so it is never claimed for a reply that was not; past the deadline the note says the
  error was not written within the one-second write deadline.
- Review found that a message waiting behind the error, cancelled by a limit, closed the writer and
  cut the error off. Fixed, with a failing test first: such a message no longer closes the writer
  once the last reply has started, and a message that gets the gate after the last reply is dropped.
- Verified: solution build with `-warnaserror` and `dotnet format --verify-no-changes` clean, all
  fast tests pass (Redis 500), the Redis library measures 100% line and branch coverage with 0
  failing members. No upstream curl measurement: it cannot speak `redis`, and no byte changed.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. redis and rediss give up on a protocol error reply one second after starting it, note it and close without an abort
