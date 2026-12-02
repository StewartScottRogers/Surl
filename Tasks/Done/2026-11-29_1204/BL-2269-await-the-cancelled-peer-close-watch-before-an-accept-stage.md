---
id: BL-2269
title: Await the cancelled peer-close watch before an Accept-stage delay hold ends
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests, Documentation/Planning/Decisions/ADR-0141-how-a-server-applies-a-command-stage-delay-or-drop.md]
requirement: none
created: 2026-11-29
completed: 2026-11-29
---
# BL-2269 — Await the cancelled peer-close watch before an Accept-stage delay hold ends

## Goal

`ServingEngine.HoldForDelayOrPeerLeavingAsync` returns only after its peer-close watch has finished.

## Context

Found while working BL-2260, by reading the code (not reproduced). The method's `finally` cancels
`holdEnded` without awaiting `watch`. The usual case relies on the cancelled watch unwinding inline
inside `Cancel()`. If the watch's transport read completes just as the delay ends, the watch can still
be running on another thread, so an implicit-TLS `UpgradeToTlsAsync` finds a watch call that has not
completed and throws `InvalidOperationException` (ADR-0141, amendment 4), or a server's first read
overlaps the watch. `CommandStageFaults.WaitForDelayOrPeerAsync` already awaits its watch.

## Acceptance criteria

- [x] A test with a connection whose watch completes asynchronously after cancellation shows that
      neither the server nor the TLS handshake starts until the watch has finished.
- [x] A watch that reports `PeerClosed` or `PeerReset` as the delay ends is handled by one rule stated
      in a code comment, with a test.
- [x] Shutdown during a hold still ends the exchange, shown by a test.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

- Reproduced in BL-2246 (2026-11-29): an `Accept` delay on an `https` listen URL with
  `new InMemoryConnection([], peerHalfClosesWhenExhausted: false)` ends the exchange with
  `InvalidOperationException: A read is pending; the connection cannot be upgraded to TLS.`, because that
  double completes a cancelled watch asynchronously. A test with it can also show the server has the whole
  head timeout left after the hold and handshake (BL-2246 covers cleartext and a stalled handshake only).
- When fixed, remove the sentence naming BL-2269 from `Surl.Core.UnitLibrary/CLAUDE.md`, if present.
  Removed.
- The rule: whichever ends first decides. A `PeerClosed`/`PeerReset` reported only after the delay ran out
  is ignored, and the handshake or the server's first read meets it. Chosen over "the late report ends the
  exchange unserved" because the existing test `ServeAsync_DelayRuleWithoutMilliseconds_FromAnotherPlan_ServesAtOnce`
  pins that a zero-length hold serves a half-closed client (the first version of the fix broke it), and
  because `CommandStageFaults` already behaves so. Recorded as ADR-0141 amendment 5.
- Added the ADR to `touches` for that amendment; no task in `Doing` named it.
- The `await` of the watch sits outside any `finally` (through `CaptureFailureAsync`): inside one, the
  compiler adds a branch no test can reach, and branch coverage fell below 100%.
- Tests are in `ServingEngineTests.AcceptHoldWatchEnding.cs` with the double `SlowUnwindingWatchConnection`;
  all six new cases failed before the fix.
- Gates: build 0 warnings; format clean; fast tests 31490 passed, 0 failed, 3 skipped over 83 assemblies;
  `Surl.Core.UnitLibrary` 100% line and branch coverage, 0 failing members. `Integration` tests were not
  run. No byte, option or exit code changed.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An Accept-stage delay hold ends only after its peer-close watch has finished, so a delayed implicit-TLS handshake completes
