---
id: BL-2191
title: Bound the write of an HTTP/2 limit GOAWAY by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Http2.UnitLibrary, Protocols/Http/Surl.Http2.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2191 — Bound the write of an HTTP/2 limit GOAWAY by one second

## Goal

An HTTP/2 connection ended for a limit gives up on its `GOAWAY` and completion of writes one second after the violation and then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Http2.UnitLibrary/Http2ConnectionServer.cs`, `EndAsync` first awaits `Task.WhenAll(answering)`, whose stream writes may be stalled, then writes a limit's error `GOAWAY` (ADR-0081 decision 5) and `CompleteWritesAsync` under `ConnectionToken`. `WriteFarewellAsync` (cancellation) is already bounded. HTTP, the HTTP proxy, gRPC and DoH use this class. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers the wait for the streams, bytes queued ahead, the `GOAWAY` and the completion of writes (cut the wait off too: a TLS close_notify takes no token). The concurrent-stream `RST_STREAM` keeps the connection and is not part of this task. A client that closed (no error) is not a limit and behaves as now. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a header block past `--max-message` ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows the same when the write that never completes is a stream's response queued ahead of the `GOAWAY`.
- [x] The existing limit and error tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Http/Surl.Http2.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Tests: `Http2LimitCloseDeadlineTests` (9). All 9 fail against the previous library and pass with the change.
- Which closes have the deadline: the `GOAWAY`s ADR-0081 decision 5's table lists as limits (header-block head
  timeout, header block or list past `--max-message`, a frame past 16384 bytes, `DATA` past a stream's window).
  Other protocol errors behave as before, ended by the idle timeout or maximum duration if the client stalls.
  This implements ADR-0006 section 5 and amendment 3, so no new ADR; `Documentation/Planning/Decisions` was
  also held by BL-2187.
- `DATA` past a stream's window: the overrun is now detected before the frame's connection `WINDOW_UPDATE` is
  written, so that write falls inside the deadline. The bytes and their order are unchanged.
- Past the deadline the streams' writes are cancelled through a token of their own, so
  `Http2RequestStream.IsExchangeCancelled` stays false and no handler writes a farewell on a limit close.
- The "answered GOAWAY" note of a limit close is now logged after the writes complete; a missed deadline or an
  `IOException` logs its own note, each naming the limit.
- Not covered: a client that stalls a write the reader is waiting on before it reads the violating frame. The
  violation is not yet seen there; the idle timeout and maximum duration end it.
- No pinned-curl run: no byte Surl sends changed. Reviewed in the session, with no separate reviewer agent.
- `/verify`: build 0 warnings, format clean; 31154 passed, 3 skipped, 1 failed -
  `StompServerConnectionTests.ServeAsync_ClientStillSendingAfterAnError_IsReadForOneSecondThenClosed`, the flaky
  test already filed as BL-2190. Its project passed 220 of 220 when rerun, and an earlier full run passed whole.
  Integration tests were not run: no socket or file-system code changed.
- Coverage (`Measure-CodeQuality.ps1 -Library Surl.Http2.UnitLibrary`): 100% line, 100% branch, 0 failing members.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A stalled HTTP/2 limit close gives up one second after the violation, without aborting the connection.
