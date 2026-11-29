---
id: BL-2213
title: Bound the write of the Socket.IO slow-consumer, ping-timeout and connect-timeout Closes by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2212]
touches: [Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-29
---
# BL-2213 — Bound the write of the Socket.IO slow-consumer, ping-timeout and connect-timeout Closes by one second

## Goal

The Socket.IO WebSocket Closes for the slow consumer (`1008`), the missing pong (`1000`) and the connect timeout (`1000`) are given up on one second after the violation, as BL-2212 did for the oversize Close, and a fault delay that holds a packet no longer holds back the end's Close.

## Context

Split from BL-2195, whose run timed out. BL-2212 adds `SocketIoLimitCloseDeadline` and `SocketIoSessionEnd.LimitClose`; this task marks the remaining limit ends. In `SocketIoSession.cs`, three ends become `LimitClose`: the slow consumer (`Outbox.TryQueue` failing), `now >= pongDue` and `now >= connectDue`. The slow consumer's deadline must also cover the stalled write queued ahead of it in the outbox.

A fault delay (`SocketIoFaults.FindAsync`) waits on `context.CancellationToken`, so a held packet keeps the read loop waiting, and with it the Close, past the ping timeout. The stash fixes this by passing the read loop's token, which the session's end cancels, through `AnswerEventAsync` and the CONNECT path into `FindAsync`. Stand-in: a test with a stalled client sees the exchange end at the deadline, and a delay fault no longer outlives the session. Nothing new to seed, reset or publish.

Taking the stash: BL-2195's run left its work in the stash whose message is `darkfactory BL-2195 20261128-164916`. Find its index N with `git stash list` by matching that message (N moves as other stashes come and go). Never apply, pop or drop it. Take a tracked file with `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`. The paths below are under `Protocols/Http/`. The stash was never built or tested: treat it as a draft.

- Take whole: `Surl.Extended.Protocol.SocketIo.UnitLibrary/SocketIoFaults.cs` (the `cancellationToken` parameter).
- Take `Surl.Extended.Protocol.SocketIo.UnitLibrary/SocketIoSession.cs` minus the binary-attachments hunk BL-2212 already landed. Use `git apply --3way`, or apply the remaining hunks by hand.
- From `Surl.Extended.Protocol.SocketIo.UnitTests/SocketIoWebSocketTransportTests.cs`, copy by hand the four tests BL-2212 left out: `ServeAsync_SlowConsumerWithAStalledWriteQueuedAhead_GivesUpOnTheCloseAfterOneSecond`, `ServeAsync_PingTimeoutWithThePingStalled_GivesUpOnTheCloseAfterOneSecond`, `ServeAsync_ConnectTimeoutWithWritesHeld_GivesUpOnTheCloseAfterOneSecond` and `ServeAsync_PingTimeoutWhileAFaultHoldsAPacket_EndsTheHoldAndWritesTheClose`. Read them with `git diff "stash@{N}^" "stash@{N}" -- <path>`.
- From `Surl.Extended.Protocol.SocketIo.UnitLibrary/CLAUDE.md`, take the faults sentence ("on a WebSocket the session's end ends the hold"), and widen the "Write deadlines" bullet to cover all four limit ends.

## Acceptance criteria

- [x] Tests show the same for the slow consumer (the stalled write queued ahead in the outbox), the ping timeout and the connect timeout.
- [x] A test shows that the ping timeout's end ends a fault delay holding an event or a CONNECT, and that the Close `1000` is then written and writes are completed, with no missed-deadline note.
- [x] The existing fault tests in `Surl.Extended.Protocol.SocketIo.UnitTests` pass unchanged.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- 2026-11-28, from BL-2212: it was written without the stash (`git stash list` was denied to its run), so its code
  differs from the stash's draft. Writes go through `SocketIoLimitCloseDeadline.WriteAsync`, which gives up a wait
  only at the deadline. `AssertEndsAtTheWriteDeadlineAsync(harness, client)` is in
  `SocketIoWebSocketTransportTests.cs`; `WaitForNoteAsync` is only in `SocketIoSessionTests.cs`. If the stash cannot
  be read, write the change from this task's Context.
- **The stash was not used.** `git stash list` was denied by this run's permission mode too; no other route to the
  stash was taken, and the change was written from this task's Context. Nothing was applied, popped or dropped.
- Delivered in the session rather than through separate `/feature` agents (the task fixes the design); the new tests
  failed first, and the `code-reviewer` agent reviewed it (no must-fix). No conformance stage: an extended server has
  no upstream curl oracle (ADR-0083), and no Close's bytes change. No new ADR: ADR-0006 section 5 and amendment 3
  decide the deadline, and ADR-0124 the delay.
- `SocketIoFaults.FindAsync` takes the token that ends the hold and hands `CommandStageFaults` a copy of the context
  carrying it, so nothing outside the Socket.IO projects changes.
- Decision: only a WebSocket's hold ends with the session (`SocketIoSession.FaultHoldToken`). A polling `POST`'s
  hold stays on the exchange that opened the session, as before: the `POST`'s own token would cut a long delay off at
  that connection's idle timeout, whose clock the hold does not pause. Filed as BL-2229.
- From the review, a held packet whose session ends is now discarded (before, it was served once the delay ran out,
  so a held `broadcast` still reached other sessions). The library's `CLAUDE.md` says so.
- Also from the review, an oversize polling body's `1009` after an upgrade has no deadline: BL-2214 already covers it
  (BL-2228, filed here for it, is Deferred as its duplicate).
- Results: `dotnet build` clean (0 warnings), `dotnet format --verify-no-changes` clean, fast tests 31271 passed,
  3 skipped, 0 failed; Socket.IO tests 308 passed (5 repeat runs), library coverage 100% line and 100% branch.

## Log

- 2026-11-28: Created (split from BL-2195).
- 2026-11-28: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The slow-consumer, ping-timeout and connect-timeout Socket.IO Closes are given up on one second after the violation, and a WebSocket session's end ends a fault delay's hold.
