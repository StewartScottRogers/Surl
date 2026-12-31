---
id: BL-3079
title: Fail only the close in the QUIC unsendable close tests
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitTests]
requirement: NFR-005
created: 2026-12-29
completed: 2026-12-29
---
# BL-3079 — Fail only the close in the QUIC unsendable close tests

## Goal

`ServeAsync_SendOfAFailedHandshakesCloseIsCancelled_StillThrowsSayingWhy` never fails by chance.

## Context

It failed once on Linux in CI run 52544925360 (pull request 285, before 1.0.0). The test (BL-3070) makes every send fail once the server's first flight is out, but the server could still have a client Initial queued, so the failure hit the answer to that one and not the close at the timeout. Surl was right to report it as a failure of the flow.

## Acceptance criteria

- [x] The sends fail only after the server has answered every datagram the client sent.
- [x] With the gap widened on purpose, the old test fails as it did in CI and the new one passes.
- [x] No production code changes.

## Notes

- `UnitTestUnsendableDatagramFlow.IsWaitingForTheClient` says when nothing is queued; the helper both unsendable close tests share waits for it.
- Reproduced with a temporary 50 ms delay in the test clock's timer cancel: 1 of 33 failed with the same error at `QuicDatagramFlowLoop.cs` line 86. After the fix, with the delay still in, 33 of 33 passed five times. The delay was removed.
- Whole solution on Windows: 0 warnings; 109 projects, 41,702 passed, 0 failed.

## Log

- 2026-12-29: Created.
- 2026-12-29: Backlog -> Doing.
- 2026-12-29: Doing -> Done. The test fails only the close; the chance failure was reproduced and is gone.
