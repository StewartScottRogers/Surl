---
id: BL-3193
title: Make Surl.Quic's application-close test stop failing now and then
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3193 — Make Surl.Quic's application-close test stop failing now and then

## Goal

`ServeAsync_ApplicationClosesWithItsCode_SendsItThenRefusesWritesReadsWhatCameAndEnds` in `Surl.Quic.UnitTests` passes every time.

## Context

Seen once on win-x64 in the whole fast suite on 2026-12-30 (BL-3179, at ee9b6e5e0): `Assert.IsInstanceOfType(writeAfterClose)` expected `OperationCanceledException` and got null. The same suite run again passed. Find whether the race is in the test or in the server.

## Acceptance criteria

- [x] The cause is recorded in Notes, and the test passes 100 runs in a row without weakening what it asserts.

## Notes

The race was in the test, not the server. The test's application passed its own token (`QuicApplicationConnection.Ended`)
to the second `CloseAsync`, made after the first had closed the connection. `QuicDatagramFlowLoop` cancels that token as
soon as it sees the close, on another thread; when it got there first, `CloseAsync` threw `OperationCanceledException`,
the script ended early, the loop swallowed that exception as the connection's end, and `writeAfterClose` stayed null.
Waiting for `Ended` right after the first close reproduced the reported failure exactly. The second call now takes
`CancellationToken.None`, as the other calls after the close already did; every assertion is unchanged and passes under
the forced ordering too. 100 runs in a row passed. No library code changed, so coverage is unaffected.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. Surl.Quic's application-close test no longer depends on when Ended is cancelled; 100 runs in a row passed
