---
id: BL-2365
title: Find the fast test that fails intermittently in whole-solution runs
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Surl.Networking.UnitTests]
requirement: none
created: 2026-12-03
completed:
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

- [ ] The failing test is named in Notes, with its failure message and the cause.
- [ ] The test no longer depends on timing. Notes record that it passed 20 runs in a row while the rest of the fast suite ran at the same time.
- [ ] The whole-solution build is clean and the fast tests are green.

## Notes

Not reproduced (2026-12-03). Ran: Surl.Networking.UnitTests fast (584 passed, 2 skipped) 40 times in a row with 24 CPU-burning jobs on a 32-thread machine (37+ completed at the time of writing, 0 failures), and one whole-solution `dotnet test Surl.slnx --filter TestCategory!=Integration` beside it (40 test projects, 0 failures). Free RAM stayed above 77 GB. Timing-suspect tests read but unchanged: UnixSocketConnectionListenerTests.DisposeAsync_WhileAnAcceptIsWaiting (200 ms delay), StreamConnectionTests / StreamConnectionPeekTests (50 ms delay before a not-yet-completed assertion; safe under load). The failing test's name is still unknown.
## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. not reproduced; needs the failing test's name from the next whole-solution failure
