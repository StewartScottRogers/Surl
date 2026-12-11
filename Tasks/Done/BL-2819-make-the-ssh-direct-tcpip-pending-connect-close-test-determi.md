---
id: BL-2819
title: Make the SSH direct-tcpip pending-connect close test deterministic
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2819 — Make the SSH direct-tcpip pending-connect close test deterministic

## Goal

`SshDirectTcpIpTests.Open_ConnectionEndsWhileTheConnectIsPending_ClosesTheOriginWithoutAChannel` passes on every run, under a loaded full-suite run as well as alone.

## Context

On 2026-12-11 this test failed once in two whole-solution fast runs, each in a different lane: BL-2666 and BL-2705. Both times it passed on a rerun of `Surl.Protocol.Ssh.UnitTests` alone (BL-2705: 1301 of 1301). It is a timing race under load. It was written for BL-2794, which opens direct-tcpip channels off the message loop. The likely race is that the test ends the connection before the pending connect has been started, or that it asserts the origin was closed before the close has run.

A flaky test erodes the integration gate. Lanes rerun and move on, and a real failure can hide behind "it flakes". Find the race and make the test wait on a signal the code gives, not on time or luck. If the race is in production code, not the test, fix it there. A connection ending mid-connect must always close the origin.

Start at `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SshDirectTcpIpTests.cs:450`.

## Acceptance criteria

- [x] The race is named in the task Notes, along with whether it was in the test or in production code.
- [x] The test waits on an explicit signal (a `TaskCompletionSource`, a fake connector's gate, or the like), not on a delay.
- [x] The test passes 50 runs in a row, run in a loop with `--filter`, and the loop's result is in the task Notes.
- [x] Every library touched stays at 100% line and branch coverage.

## Notes

- Race: in the test, not production. After the client ended its writes the test did a single `Task.Yield()` and then released the pending connect, so on a loaded machine the release could run before the server had marked the connection as ending, and the open was then confirmed. Production code is right: `RegisterReserved` checks `ending` under `channelsGate`.
- Fix: the test opens a second channel to a settled origin, ends the client writes, and waits on that origin's new `SshTestPipeConnection.AbortedSignal` (a `TaskCompletionSource`), which the server completes only after marking the connection as ending. Then it releases the gated connect and asserts the pending origin was aborted and no channel opened for it.
- Loop: 50 runs in a row of the test with `--filter` and `--no-build`: pass=50 fail=0.
- Coverage: only test code changed; no library touched.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Race was in the test (Task.Yield); now waits on the abort signal; 50/50 runs pass
