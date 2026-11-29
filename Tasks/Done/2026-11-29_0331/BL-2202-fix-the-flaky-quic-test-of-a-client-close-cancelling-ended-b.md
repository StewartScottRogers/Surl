---
id: BL-2202
title: Fix the flaky QUIC test of a client close cancelling Ended before the draining state ends
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2202 — Fix the flaky QUIC test of a client close cancelling Ended before the draining state ends

## Goal

`QuicDatagramFlowServerTests.ServeAsync_ClientClosesTheConnection_CancelsEndedBeforeTheDrainingStateEnds` passes however its threads are scheduled.

## Context

Seen while working BL-2185 (2026-11-28) on Windows: the test failed once (289 ms) in a solution-wide `dotnet test --filter "TestCategory!=Integration"`, with no QUIC change in the work tree; it passed when `Protocols/Http/Surl.Quic.UnitTests` ran again alone and in the next solution-wide run. The failure message was not captured, so the cause is unknown. The test is in `Protocols/Http/Surl.Quic.UnitTests/QuicDatagramFlowServerTests.cs`; BL-1922 (done) fixed an earlier flaky closing-state test there.

## Acceptance criteria

- [x] Notes name the race that makes the test fail, shown by a change that makes it fail every time on the unfixed code.
- [x] The race is fixed, in the test or in the library, without `Thread.Sleep`, a retry or a longer timeout.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- Race: the test double `UnitTestApplicationProtocol.ServeAsync` counted the call
  (`Interlocked.Increment(ref calls)`) before it stored `Connection`. The test waits on a thread
  for `protocol.Calls == 1`, then reads `protocol.Connection!.Ended`; when the server's thread is
  held between the two statements, `Connection` is still null and the test throws
  `NullReferenceException`.
- Shown: with `SpinWait.SpinUntil(() => false, 500);` put between the two statements of the
  unfixed code, the test failed 5 of 5 runs (283 to 893 ms) with `NullReferenceException` at the
  `UntilAsync` condition that reads `protocol.Connection!.Ended`. With the statements swapped and
  the same wait still between them, it passed 5 of 5. The wait was then removed.
- Not proven: the message of the failure seen in BL-2185 was not captured, so that it was this
  race is inferred from the code. 20000 runs of the unfixed test, 96 at a time, did not fail, and
  reading the flow loop, the draining state and the fake clock found no other race.
- Fix: in the test double only. It stores `Connection`, then counts the call, and reads the count
  with `Volatile.Read`, so a test that sees a call counted also sees its connection. The library is
  unchanged. No regression test was added: it would need a seam inside the double only to hold it
  between two statements.
- Verified: `dotnet build -warnaserror` clean (0 warnings), fast tests 31294 passed, 3 skipped,
  0 failed, format check of the changed file clean, `Surl.Quic.UnitTests` 515 of 515 in 20
  consecutive runs.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The QUIC draining-state test no longer races the test application protocol: Connection is stored before the call is counted
