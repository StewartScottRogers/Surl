---
id: BL-2212
title: Bound the write of a Socket.IO oversize-message Close by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2212 — Bound the write of a Socket.IO oversize-message Close by one second

## Goal

A Socket.IO WebSocket Close `1009` for a message past `--max-message` is given up on one second after the violation, on `ExchangeContext.TimeProvider`, and the exchange then ends with no abort and no linger. This task builds the deadline type that every later limit Close uses.

## Context

Split from BL-2195, whose run timed out. In `Surl.Extended.Protocol.SocketIo.UnitLibrary`, `SocketIoWebSocketTransport.CarryAsync` awaits the outbox writer under `context.CancellationToken`. `WriteCloseAsync` then writes `CLOSE`, completes writes and lingers under the same token, so a stalled client holds the exchange open. ADR-0006 section 5 and amendment 3 set the rule: the deadline runs from the violation and covers bytes queued ahead, the Close and the completion of writes. Cut the wait itself off too (`.AsTask().WaitAsync(token)`), because a TLS close_notify takes no token. The linger follows only a Close written in time. `SayFarewellAsync` already has its own second; the stash also wraps its `CompleteWritesAsync` the same way. Stand-in: a test with a stalled client sees the exchange end at the deadline. Nothing new to seed, reset or publish.

Taking the stash: BL-2195's run left its work in the stash whose message is `darkfactory BL-2195 20261128-164916`. Find its index N with `git stash list` by matching that message (N moves as other stashes come and go). Never apply, pop or drop it. Take a tracked file with `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`, and the untracked file with `git show "stash@{N}^3:<path>" > <path>`. The paths below are under `Protocols/Http/`. The stash was never built or tested: treat it as a draft, build it and fix what fails.

Take these files whole from the stash:
- `Surl.Extended.Protocol.SocketIo.UnitLibrary/SocketIoLimitCloseDeadline.cs` (untracked, so from `^3`): the deadline type, with `Duration`, `WriteToken` and `StartFor(end)`.
- `Surl.Extended.Protocol.SocketIo.UnitLibrary/SocketIoSessionEnd.cs`: `IsForALimit` and `LimitClose`.
- `Surl.Extended.Protocol.SocketIo.UnitLibrary/SocketIoWebSocketTransport.cs`: the deadline threaded through `CarryAsync`, `WriteOutboxAsync`, `WriteEndAsync`, `WriteCloseAsync` and the upgrade's failure, with `FrameTooLarge` and `MessageTooLarge` as `LimitClose`.
- `Surl.Extended.Protocol.SocketIo.UnitTests/UnitTestDuplexConnection.cs` (`IsAborted`, `HoldWriteCompletion`) and `Surl.Extended.Protocol.SocketIo.UnitTests/SocketIoClient.cs` (`ProbeAsync` takes a context).

Take these files in part:
- `Surl.Extended.Protocol.SocketIo.UnitLibrary/SocketIoSession.cs`: only the hunk that makes the binary-attachments `MessageTooBig` end a `LimitClose`. Make that one-line edit by hand; the other hunks belong to BL-2213.
- `Surl.Extended.Protocol.SocketIo.UnitTests/SocketIoWebSocketTransportTests.cs`: apply it whole, then remove the four tests BL-2213 owns (`ServeAsync_SlowConsumerWithAStalledWriteQueuedAhead_...`, `ServeAsync_PingTimeoutWithThePingStalled_...`, `ServeAsync_ConnectTimeoutWithWritesHeld_...`, `ServeAsync_PingTimeoutWhileAFaultHoldsAPacket_...`). Keep the rest, with `AssertEndsAtTheWriteDeadlineAsync` and `WaitForNoteAsync`.
- `Surl.Extended.Protocol.SocketIo.UnitLibrary/CLAUDE.md`: take the "Write deadlines" bullet, reworded to say that only the oversize ends are marked so far.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an oversize WebSocket message ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed (`ServeAsync_OversizeMessageWithWritesHeld_GivesUpOnTheCloseAfterOneSecond`, and the probed-session twin `ProbeThenServeAsync_OversizeMessageWithWritesHeld_GivesUpOnTheCloseAfterOneSecond`).
- [x] A test whose `CompleteWritesAsync` never finishes, whatever its token, shows the same at one second with no linger. Another shows that the completion of the cancelled-for-a-limit farewell is cut off at the farewell's own second.
- [x] A test shows that an exchange cancelled while a limit Close is stalled ends cancelled with no missed-deadline note. Another shows that a protocol-error Close (`1002`) still has no deadline.
- [x] The existing WebSocket close tests in `Surl.Extended.Protocol.SocketIo.UnitTests` pass unchanged.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- **The stash was not used.** `git stash list` was denied by the run's permission mode, and no other route to the
  stash was taken. The change was written from this task's Goal and Context instead. Nothing was applied, popped or
  dropped.
- Delivered in the session rather than through separate `/feature` agents (the task fixes the design); the
  `code-reviewer` agent reviewed it. No conformance stage: an extended server has no upstream curl oracle (ADR-0083),
  and the Close's bytes are unchanged. No new ADR: ADR-0006 section 5 and amendment 3 already decide the rule.
- `SocketIoLimitCloseDeadline` has `Duration`, `WriteToken`, `StartFor(end)`, and also `HasPassed` and
  `WriteAsync(write)`, which every outbox write and the end's Close go through.
- Review finding, fixed with a failing test first: giving up the wait on the exchange's cancellation too let the
  farewell write while the cancelled outbox write was still unwinding (`SslStream` refuses a second pending write).
  Only the deadline gives up a wait now; an exchange cancellation cancels the call itself.
  Test: `ServeAsync_CancelledForALimitWhileAStalledWriteStillUnwinds_WritesTheFarewellOnlyOnceItHas`.
- Results: `dotnet build` clean (0 warnings), fast tests pass, Socket.IO tests 301 passed (5 repeat runs), library
  coverage 100% line and 100% branch.

## Log

- 2026-11-28: Created (split from BL-2195).
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. An oversize Socket.IO WebSocket Close 1009 is given up on one second after the violation, with no abort and no linger.
