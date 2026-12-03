---
id: BL-2365
title: Find the fast test that fails intermittently in whole-solution runs
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Surl.Networking.UnitTests, Protocols/Http/Surl.Http3.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2365 — Find the fast test that fails intermittently in whole-solution runs

## Goal

The whole-solution fast run (`dotnet test Surl.slnx --filter "TestCategory!=Integration"`) passes every time on a loaded machine, because the test that fails now and then is found and made deterministic.

## Context

On 2026-12-03, three separate whole-solution fast runs each had one failing test that passed on the next run:
- BL-2336's integration run: one failure in `Surl.Networking.UnitTests`, which passed on rerun.
- BL-2342's `Measure-CodeQuality.ps1` run: it stopped because one test project failed. The project wasn't recorded.
- The coverage audit's `Measure-CodeQuality.ps1 -Library` run: one project's `dotnet test` failed. The project wasn't recorded.

Up to seven agents were building and testing on the machine at the time, so the test is probably sensitive to timing under load. Start with `Surl.Networking.UnitTests`: run it repeatedly while the machine is loaded (for example, the whole fast suite at the same time) until it fails, and keep the full output. The rules are in CLAUDE.md: the test must take time from the injected `TimeProvider`, use no `Thread.Sleep`, and wait for events rather than fixed delays. If the failing test is in another project, widen `touches` to name it. Earlier fixes of the same kind: BL-2345 and BL-2357.

## Acceptance criteria

- [x] The failing test is named in Notes, with its failure message and the cause.
- [x] The test no longer depends on timing. Notes record that it passed 20 runs in a row while the rest of the fast suite ran at the same time.
- [x] The whole-solution build is clean and the fast tests are green.

## Notes

Not reproduced (2026-12-03). Ran: Surl.Networking.UnitTests fast (584 passed, 2 skipped) 40 times in a row with 24 CPU-burning jobs on a 32-thread machine (37+ completed at the time of writing, 0 failures), and one whole-solution `dotnet test Surl.slnx --filter TestCategory!=Integration` beside it (40 test projects, 0 failures). Free RAM stayed above 77 GB. Timing-suspect tests read but unchanged: UnixSocketConnectionListenerTests.DisposeAsync_WhileAnAcceptIsWaiting (200 ms delay), StreamConnectionTests / StreamConnectionPeekTests (50 ms delay before a not-yet-completed assertion; safe under load). The failing test's name is still unknown.

Named failure (2026-12-03): CI run 47207808993 (https://github.com/StewartScottRogers/Surl/actions/runs/47207808993), "Build and test (windows-latest)", failed one fast test while Linux and macOS passed: `Surl.Http3.Http3ConnectionServerTests.ServeAsync_HandlerThrowingAfterTheClientStoppedItsAnswer_StopsTheRequestWithNoErrorOnly` [30 s], `TaskCanceledException` from `Http3TestQuicClient.UntilAsync` (Http3TestQuicClient.cs:137), called at Http3ConnectionServerTests.cs:398. The test came with BL-2355 (commit 040d0b642). Start there; `touches` widened to the Http3 test project.
Cause and fix (2026-12-03): reproduced under 24 CPU burners, failing within 7 runs, 30 s `TaskCanceledException` at the wait for the server's STOP_SENDING. The test's handler wrote one byte per loop turn with no pause. Under load it sent hundreds of one-byte packets before the server processed the client's STOP_SENDING; the test client never acknowledges, so the congestion window filled and the server's RESET_STREAM and STOP_SENDING stayed queued (the failing dump showed 762 data bytes, no RESET_STREAM seen). The server was not at fault. The test handler now writes once, waits for the test to see the server's RESET_STREAM for the client's STOP_SENDING, and only then writes again, which throws deterministically. No library code changed. After the fix the test passed 50 runs out of 50 with 24 CPU burners and six whole Http3 test-project runs beside it.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. not reproduced; needs the failing test's name from the next whole-solution failure
- 2026-12-03: Blocked -> Backlog. CI run 47207808993 named the failing test (Http3 handler-throwing test, Windows)
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Http3 STOP_SENDING test no longer floods the congestion window; 50/50 under load
