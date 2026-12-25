---
id: BL-3014
title: Close in order on macOS after a TLS read failed on a malformed record
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-3014 — Close in order on macOS after a TLS read failed on a malformed record

## Goal

On every platform, a connection whose TLS read failed on a malformed record still ends its sending side and discards what the client sent before it closes, and the macOS fast tests pass.

## Context

`CancelledSecuredReadTests.DisposeAsync_TheUnfinishedSecuredReadFailsOnAMalformedRecord_StillDiscardsUnderTls` (BL-3011) fails on macOS at `Assert.IsTrue(server.ReadToEnd)`: 4 of 4 runs that reached it, on Apple silicon and Intel (CI jobs 159866520835, 159871042983, 159887771327; release run 51723814041, job 159896562269). It passes on Windows and Linux. It stopped the 0.4.0-preview.34 release run, so nothing was published.

Not slowness: two of the four took about a second or less, inside the 2 s lingering time. Likely cause, read from the code and not shown on a Mac: the malformed record puts the platform's TLS context in error, so `SslStream.ShutdownAsync` throws there. `CompleteWritesAsync` then never reaches `ShutdownSend` nor sets `writesCompleted`, `TryCompleteWritesAsync` swallows the failure, and `DisposeAsync` skips `DiscardUnreadBytesAsync`. Before BL-3011 the cancelled read was not left running, so TLS never saw the bad record at the close.

## Acceptance criteria

- [ ] A test that runs on every platform and failed before the fix shows that a close whose close_notify cannot be sent still ends the sending side and discards what the client sent, in the same time limits.
- [ ] The macOS `Build and test` job passes on the commit, named in the Notes with its run.
- [ ] No test is skipped or weakened on macOS to get there.
- [ ] `Surl.Networking.UnitLibrary` has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
