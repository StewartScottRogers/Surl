---
id: BL-2190
title: Keep the STOMP linger tests from advancing the clock before the linger timer exists
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2190 — Keep the STOMP linger tests from advancing the clock before the linger timer exists

## Goal

`ServeAsync_ClientStillSendingAfterAnError_IsReadForOneSecondThenClosed` and the other linger tests advance or cancel only once the broker is lingering, so they pass every time.

## Context

Found while working BL-2143 (2026-11-28): in one full fast-test run the test above failed with `System.TimeoutException` after 30 s (`StompServerConnectionTests.cs` line 364); the STOMP test project then passed 3 of 3 runs alone. Likely cause, from reading only: it waits for `connection.Written.Length > 0 && clock.PendingTimerCount == 1`, which the error write deadline's timer (BL-2141) also satisfies before it is disposed, so `clock.Advance(StompServerConnection.Linger)` can run before the linger's timer exists. `ServeAsync_CancelledWhileLingering_Throws` waits the same way. Stand-in: nothing to add; tests only.

## Acceptance criteria

- [x] Each linger test in `Surl.Extended.Protocol.Stomp.UnitTests` waits on a condition that is true only once the linger has started (for example the completion of writes and the linger's pending read or timer).
- [x] No production file changes.
- [x] `dotnet test Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests` passes 20 runs in a row.

## Notes

- The linger tests are `ServeAsync_ClientStillSendingAfterAnError_IsReadForOneSecondThenClosed` and
  `ServeAsync_CancelledWhileLingering_Throws`. Both now await
  `UnitTestStompClientConnection.ReadAfterCompletedWrites`, which completes when a read starts after
  the writes were completed. Only the linger reads then, and `LingerAsync` creates its timer before that
  read. Chosen over a timer count because it needs no polling and no other timer can satisfy it.
- The first test also asserts the log lacks the missed-write-deadline note, so a clock advanced too early
  fails it instead of passing without a linger.
- Cause confirmed: with a temporary 300 ms delay in the fake's `CompleteWritesAsync` (removed again), the
  old wait advanced the clock during the write deadline and the first test failed on that assertion; the
  new wait passed.
- The `ErrorWriteDeadline` tests count timers while the deadline is the only one; they are not linger tests
  and are unchanged.
- 2026-11-29: STOMP tests 220 passed in each of 20 consecutive runs; build clean, format clean, fast tests
  31279 passed, 3 skipped.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The STOMP linger tests advance or cancel only once the linger's read has started, so the clock cannot run ahead of the linger timer
