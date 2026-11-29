---
id: BL-2260
title: Upgrade a connection to TLS after a peer-close watch left a read waiting
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Documentation/Planning/Decisions/ADR-0141-how-a-server-applies-a-command-stage-delay-or-drop.md, Documentation/Planning/Decisions/ADR-0113-how-the-nats-server-answers-nats-and-natss.md]
requirement: none
created: 2026-11-29
completed: 2026-11-29
---
# BL-2260 — Upgrade a connection to TLS after a peer-close watch left a read waiting

## Goal

`StreamConnection.UpgradeToTlsAsync` completes the handshake after
`WatchForPeerCloseAsync` was cancelled with its transport read still waiting.

## Context

Found while working BL-2203. A cancelled watch leaves its read in flight on purpose (ADR-0141,
amendment 2), and `ThrowIfCannotUpgrade` refuses an upgrade while that read waits
(`InvalidOperationException`, "A read or write is pending"). A temporary test on 2026-11-29
confirmed it: start an `SslStream` client handshake over `InMemoryDuplexStream`, watch with a
64 KiB bound, cancel the watch after 500 ms, then upgrade - the upgrade threw. The watch reads
the ClientHello, starts another read for the rest of its bound, and that read is still waiting
when the delay ends.

So, by reading the code (not yet run end to end): a delay fault rule at the `Accept` stage on an
implicit-TLS listener (`ServingEngine.HoldForDelayOrPeerLeavingAsync`, then the handshake), and a
`Command`-stage delay on a STARTTLS command (`CommandStageFaults.HoldAsync`, then the server's
upgrade), break the handshake of a client that stayed. The existing test
`UpgradeToTlsAsync_AfterAWatchReadAheadTheClientHello_CompletesTheHandshake` uses a 5-byte bound,
which ends the watch as `BufferFull` with no read waiting, so it misses this.

Likely fix: hand the handshake a stream that returns the read-ahead bytes, then the waiting read's
bytes, then the transport. A pending `ReadAsync` or watch must still be refused. Decide whether a
timed-out peek's waiting read (pinned by
`UpgradeToTlsAsync_WhileAPeeksReadWaits_ThrowsInvalidOperationException`) is accepted the same way,
and record it as an ADR-0113 / ADR-0141 amendment.

## Acceptance criteria

- [x] A new test in `StreamConnectionWatchTests` cancels a watch whose read is still waiting, after
      it read part or all of a ClientHello, upgrades, and the handshake completes with no byte lost.
- [x] A new test does the same with a watch cancelled before the client sent anything.
- [x] `UpgradeToTlsAsync_WhileAWatchWaits_ThrowsInvalidOperationException` still passes.
- [x] The ADR amendment and `Foundation/Surl.Networking.UnitLibrary/CLAUDE.md` state which waiting
      reads an upgrade accepts.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

- Design: `ReadAheadPrefixStream` now takes the connection's untaken transport read and serves the
  read-ahead bytes, then that read's bytes, then the transport. The upgrade refuses only while a
  read, peek, watch or write call has not completed; `PeekByteAsync` now marks itself pending.
- Decided: a timed-out or cancelled peek's read is accepted like a cancelled watch's, because no
  caller waits on it and both share one read (ADR-0141 amendment 4, ADR-0113 amendment 2). So
  `UpgradeToTlsAsync_WhileAPeeksReadWaits_ThrowsInvalidOperationException` was replaced by
  `..._AfterATimedOutPeekWhoseReadStillWaits_CompletesTheHandshake`, with refusal tests for a live
  peek and for a read waiting on a peek's read.
- A read that had already failed before the upgrade now surfaces as `TlsHandshakeException`
  (an `IOException`), not a bare `IOException`.
- Fixed on the way: a zero-length read with read-ahead bytes left no longer reaches the transport.
- Gates: build 0 warnings; format clean; fast tests green (Networking 582 passed, 2 platform skips);
  Networking `Integration` tests 27 passed; 100% line and branch coverage on both changed source
  files, measured before a field rename and one added test. Review: no must-fix items. Conformance
  stage skipped: no option, exit code or wire byte changed.
- Filed: BL-2261 (the engine's `Accept` hold does not await its cancelled watch), BL-2262 (end-to-end
  proof of delayed TLS handshakes, including with pinned curl).

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A TLS upgrade takes over the read an ended watch or timed-out peek left waiting, so a delayed client's handshake completes
