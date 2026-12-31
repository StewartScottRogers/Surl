---
id: BL-3072
title: Cancel the two Telnet idle-period tests on what they wait for, not after 100 ms
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Terminal/Surl.Protocol.Telnet.UnitTests/TelnetUpstreamTestCaseRepliesTests.cs]
requirement: none
created: 2026-12-28
completed: 2026-12-28
---
# BL-3072 — Cancel the two Telnet idle-period tests on what they wait for, not after 100 ms

## Goal

A slow machine cannot fail the two Telnet tests that cancel serving after 100 ms of real time.

## Context

Found by BL-3071. In `TelnetUpstreamTestCaseRepliesTests`, `ServeAsync_ClientSendsNothing_WaitsWithoutClosingForTheIdlePeriod` and
`ServeAsync_CancelledWhileWaitingForTheIdlePeriod_Throws` call `CancelAfter(100 ms)` before serving starts, then assert what was
written or received. A machine stalled for more than 100 ms cancels before those bytes are there.

## Acceptance criteria

- [x] Both tests cancel only once the bytes they assert have been written or received, and assert the same bytes and exception as before.

## Notes

No timer of real time is left. The fakes complete every read and write at once, so the task `ServeAsync` returns is already at
the server's pending read; each test asserts its bytes there, then cancels. Both run on the test project's
`ManualTimeProvider`. The first asserts that no idle timer is pending and that serving has not ended after the clock moves past
the idle period; with the server changed to start the idle period before the client has sent anything, it failed on "No idle
period runs before the client has sent something." A server that had ended serving would fail `Assert.IsFalse(serving.IsCompleted)`
or the expected `OperationCanceledException`. The second asserts that one idle timer is pending when it cancels.

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. The two Telnet idle-period tests cancel at the server's pending read and use no real time.
