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
completed:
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

- [ ] Tests show the same for the slow consumer (the stalled write queued ahead in the outbox), the ping timeout and the connect timeout.
- [ ] A test shows that the ping timeout's end ends a fault delay holding an event or a CONNECT, and that the Close `1000` is then written and writes are completed, with no missed-deadline note.
- [ ] The existing fault tests in `Surl.Extended.Protocol.SocketIo.UnitTests` pass unchanged.
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- 2026-11-28, from BL-2212: it was written without the stash (`git stash list` was denied to its run), so its code
  differs from the stash's draft. Writes go through `SocketIoLimitCloseDeadline.WriteAsync`, which gives up a wait
  only at the deadline. `AssertEndsAtTheWriteDeadlineAsync(harness, client)` is in
  `SocketIoWebSocketTransportTests.cs`; `WaitForNoteAsync` is only in `SocketIoSessionTests.cs`. If the stash cannot
  be read, write the change from this task's Context.

## Log

- 2026-11-28: Created (split from BL-2195).
- 2026-11-28: Backlog -> Doing.
