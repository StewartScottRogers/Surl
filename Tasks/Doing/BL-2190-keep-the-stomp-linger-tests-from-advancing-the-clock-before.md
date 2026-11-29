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
completed:
---
# BL-2190 — Keep the STOMP linger tests from advancing the clock before the linger timer exists

## Goal

`ServeAsync_ClientStillSendingAfterAnError_IsReadForOneSecondThenClosed` and the other linger tests advance or cancel only once the broker is lingering, so they pass every time.

## Context

Found while working BL-2143 (2026-11-28): in one full fast-test run the test above failed with `System.TimeoutException` after 30 s (`StompServerConnectionTests.cs` line 364); the STOMP test project then passed 3 of 3 runs alone. Likely cause, from reading only: it waits for `connection.Written.Length > 0 && clock.PendingTimerCount == 1`, which the error write deadline's timer (BL-2141) also satisfies before it is disposed, so `clock.Advance(StompServerConnection.Linger)` can run before the linger's timer exists. `ServeAsync_CancelledWhileLingering_Throws` waits the same way. Stand-in: nothing to add; tests only.

## Acceptance criteria

- [ ] Each linger test in `Surl.Extended.Protocol.Stomp.UnitTests` waits on a condition that is true only once the linger has started (for example the completion of writes and the linger's pending read or timer).
- [ ] No production file changes.
- [ ] `dotnet test Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests` passes 20 runs in a row.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
