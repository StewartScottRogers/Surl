---
id: BL-2269
title: Await the cancelled peer-close watch before an Accept-stage delay hold ends
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests]
requirement: none
created: 2026-11-29
completed:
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

- [ ] A test with a connection whose watch completes asynchronously after cancellation shows that
      neither the server nor the TLS handshake starts until the watch has finished.
- [ ] A watch that reports `PeerClosed` or `PeerReset` as the delay ends is handled by one rule stated
      in a code comment, with a test.
- [ ] Shutdown during a hold still ends the exchange, shown by a test.
- [ ] `dotnet build` is clean and the fast tests pass.

## Notes

- Reproduced in BL-2246 (2026-11-29): an `Accept` delay on an `https` listen URL with
  `new InMemoryConnection([], peerHalfClosesWhenExhausted: false)` ends the exchange with
  `InvalidOperationException: A read is pending; the connection cannot be upgraded to TLS.`, because that
  double completes a cancelled watch asynchronously. A test with it can also show the server has the whole
  head timeout left after the hold and handshake (BL-2246 covers cleartext and a stalled handshake only).
- When fixed, remove the sentence naming BL-2269 from `Surl.Core.UnitLibrary/CLAUDE.md`, if present.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
