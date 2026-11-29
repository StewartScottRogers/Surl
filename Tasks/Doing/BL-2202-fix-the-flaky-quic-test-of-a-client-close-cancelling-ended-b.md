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
completed:
---
# BL-2202 — Fix the flaky QUIC test of a client close cancelling Ended before the draining state ends

## Goal

`QuicDatagramFlowServerTests.ServeAsync_ClientClosesTheConnection_CancelsEndedBeforeTheDrainingStateEnds` passes however its threads are scheduled.

## Context

Seen while working BL-2185 (2026-11-28) on Windows: the test failed once (289 ms) in a solution-wide `dotnet test --filter "TestCategory!=Integration"`, with no QUIC change in the work tree; it passed when `Protocols/Http/Surl.Quic.UnitTests` ran again alone and in the next solution-wide run. The failure message was not captured, so the cause is unknown. The test is in `Protocols/Http/Surl.Quic.UnitTests/QuicDatagramFlowServerTests.cs`; BL-1922 (done) fixed an earlier flaky closing-state test there.

## Acceptance criteria

- [ ] Notes name the race that makes the test fail, shown by a change that makes it fail every time on the unfixed code.
- [ ] The race is fixed, in the test or in the library, without `Thread.Sleep`, a retry or a longer timeout.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
