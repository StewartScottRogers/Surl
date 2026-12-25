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
completed: 2026-12-25
---
# BL-3014 — Close in order on macOS after a TLS read failed on a malformed record

## Goal

On every platform, a connection whose TLS read failed on a malformed record still ends its sending side and discards what the client sent before it closes, and the macOS fast tests pass.

## Context

`CancelledSecuredReadTests.DisposeAsync_TheUnfinishedSecuredReadFailsOnAMalformedRecord_StillDiscardsUnderTls` (BL-3011) fails on macOS at `Assert.IsTrue(server.ReadToEnd)`: 4 of 4 runs that reached it, on Apple silicon and Intel (CI jobs 159866520835, 159871042983, 159887771327; release run 51723814041, job 159896562269). It passes on Windows and Linux. It stopped the 0.4.0-preview.34 release run, so nothing was published.

Not slowness: two of the four took about a second or less, inside the 2 s lingering time. The cause first read from the code (`SslStream.ShutdownAsync` throws on macOS, so no FIN and no discard) was wrong for macOS; see Notes. Before BL-3011 the cancelled read was not left running, so TLS never saw the bad record at the close.

## Acceptance criteria

- [x] A test that runs on every platform and failed before the fix shows that a close whose close_notify cannot be sent still ends the sending side and discards what the client sent, in the same time limits.
- [x] The macOS `Build and test` job passes on the commit, named in the Notes with its run.
- [x] No test is skipped or weakened on macOS to get there.
- [x] `Surl.Networking.UnitLibrary` has 100% line and branch coverage, measured before this box is ticked.

## Notes

- Run 51731065939 (first fix: FIN still sent when close_notify fails): the macOS job still failed, only on the BL-3011 test, so a failing close_notify is not the macOS cause.
- A temporary probe in that run, after a read failed on the malformed record: macOS `Tls12 read threw SslException: decryption failure`, then `ShutdownAsync succeeded`; Linux `Tls13 read threw SslException: ... SSL_ERROR_SSL`, then `ShutdownAsync threw OpenSslCryptographicException: ... shutdown while in init`; Windows `Tls13 read threw Win32Exception`, then `ShutdownAsync succeeded`.
- macOS cause. Observed on a Mac (run 51736180591, attempt 2): an `SslStream` read pending while close_notify is sent, then given a malformed record, returns 0 bytes with the transport still open (`SslStream_AReadPendingAcrossItsShutdown_...`; Linux and Windows throw IOException), and the BL-3011 test that failed 4 of 4 before now passes. Inferred: that in the failing runs `StreamConnection` took that 0 for the client's half-close and so skipped the discard. Now only the transport's own end stops the discarding. A platform-neutral test (the pending read ends before the transport does) failed before this fix.
- The first fix is kept because Linux needs it: `DisposeAsync_AfterASecuredReadFailedOnAMalformedRecord_StillEndsTheSendSideAndDiscardsUnderTls` passes with it and fails without it (.NET 10 SDK Docker image).
- Run 51736180591 (both fixes, commit `c0b151cc0`): Ubuntu (812 passed) and Windows (832 passed) Networking tests green, the pending read threw IOException on both. Attempt 1 of the macOS job got no Mac; attempt 2 (only that job rerun, job 159954723305) passed on `c0b151cc0`: 798 Networking tests passed, none failed. The landed `Foundation/` is identical to that commit.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-25: Doing -> Done. macOS job passed in run 51736180591 attempt 2 on c0b151cc0
