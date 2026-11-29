---
id: BL-2215
title: Bound the write of the WebSocket CLOSE 1009 and its completion of writes by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2215 — Bound the write of the WebSocket CLOSE 1009 and its completion of writes by one second

## Goal

The `ws` and `wss` server gives up on a `CLOSE` 1009 (frame or message past `--max-message`) and its completion of writes one second after the violation, then closes with no abort and no linger. The data frame that may be queued ahead of the `CLOSE` is BL-2216's.

## Context

Split from BL-2193, whose run finished and verified all of this and then timed out before committing. Its work is in the stash named `darkfactory BL-2193 20261128-164916`. Find its index N with `git stash list` (match the message; the index shifts as other lanes stash). ADR-0006 section 5 and amendment 3 say the deadline runs on `context.TimeProvider` from the violation and covers the `CLOSE` and the completion of writes. The wait is cut off too, because a TLS close_notify takes no token. A lingering close follows only a `CLOSE` written in time. The 1001 close (`TryWriteGoingAwayCloseAsync`, `LimitCloseWriteDeadline`) is already bounded.

Take from the stash (lanes may not run git checkout or git stash):

- Untracked fake: `git show "stash@{N}^3:Protocols/Http/Surl.Protocol.Ws.UnitTests/ControlledClientConnection.cs" > Protocols/Http/Surl.Protocol.Ws.UnitTests/ControlledClientConnection.cs`
- Untracked tests: `git show "stash@{N}^3:Protocols/Http/Surl.Protocol.Ws.UnitTests/WsMessageTooBigDeadlineTests.cs" > Protocols/Http/Surl.Protocol.Ws.UnitTests/WsMessageTooBigDeadlineTests.cs`. Then delete the tests that need BL-2216's reading during a data frame: `DataFrameQueuedAheadOfTheClose_NeverWritten_IsGivenUpAfterOneSecond`, `OneDeadline_CoversTheDataFrameQueuedAhead_AndTheClose`, `DataFrameAndClose_WrittenInTime_AreFollowedByTheLingeringClose`, `Ping_WhileADataFrameIsWritten_IsAnsweredOnceItIsWritten`, `ConnectionReset_WhileADataFrameIsWritten_IsNotedOnceTheWriteEnds`, and the `false` DataRow of `LimitCancellation_WhileTheClose1009IsDue_GivesItUp_WithNo1001`.
- Tracked, whole diffs: `git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Protocol.Ws.UnitTests/WsServerHarness.cs Protocols/Http/Surl.Protocol.Ws.UnitTests/WsClosingTests.cs | git apply`. `WaitUntilAsync` moves from `WsClosingTests` to `WsServerHarness`.
- Tracked, `Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WebSocketExchange.cs`: `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`, then take out the data-frame half by hand so this task's tests cover every line and branch. That means restoring `SendMessageAsync`'s direct `connection.WriteAsync(frame, ...)` (now under `writeCancellation.Token`) and deleting `TryWriteDataFrameAsync` and `AnswerFramesReadDuringAsync` and their remarks paragraph sentences about reading during a data frame. Keep `writeCancellation`, `messageTooBigDeadline`, `gaveUpWriting`, `CloseAsTooBig`, `TryFinishWritingAsync`, `WriteCloseAndCompleteWritesAsync` and the split `CloseAsync`.
- Docs: apply the same way the stash's `Protocols/Http/Surl.Protocol.Ws.UnitLibrary/CLAUDE.md` and `WsProtocolServer.cs` remarks, keeping only the sentences true without BL-2216 (no "behind any data frame", no reading while a file or listing frame is written).

The stash's run notes: against unchanged code the deadline tests failed (no deadline timer was created). The idle timeout or maximum duration arriving inside the second gives the 1009 up too, with its own note, and no `CLOSE` 1001 follows a decided 1009 (a second write over a stalled one throws on TLS). Shutdown still cancels. A fault rule's chosen close and a client's own 1009 echoed back are no limit and have no deadline. No ADR: this implements ADR-0006 section 5 and amendment 3.

Stand-in: a test with a stalled client sees the exchange end at the deadline. There is nothing new to seed, reset or publish.

## Acceptance criteria

- [x] `WsMessageTooBigDeadlineTests.Close1009_NeverWritten_IsGivenUpAfterOneSecond_WithNoAbortAndNoLinger` (frame and reassembled message) shows a frame past `--max-message`, with a write that never completes, ends the exchange once one second has passed on a `ManualTimeProvider` and not before, without aborting the connection, with the exchange-log note that the deadline passed.
- [x] A test shows no linger follows a missed deadline (no third timer is created), including `CompletionOfWrites_ThatNeverEndsAndTakesNoToken_IsGivenUpAfterOneSecond`, `Shutdown_WhileTheClose1009IsWritten_EndsTheExchange` and the CLOSE-stalled row of `LimitCancellation_WhileTheClose1009IsDue_GivesItUp_WithNo1001`.
- [x] The existing close tests still send the same bytes and close as before.
- [x] `dotnet build Protocols/Http/Surl.Protocol.Ws.UnitTests -warnaserror` is clean, `Surl.Protocol.Ws.UnitLibrary` stays at 100% line and branch coverage, and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- 2026-11-28: Delivered from the stash (commit `956aa4f83`, found with `git log -g refs/stash`,
  since `git stash list` is denied to lanes). Plan, tests and code were already written, so the
  feature stages ran in one session with no subagents. No ADR: this implements ADR-0006 section 5
  and amendment 3. No upstream curl measurement: no byte surl sends changed.
- Departure from Context: `gaveUpWriting` was not kept. Without BL-2216's data-frame writes nothing
  can set it before `CloseAsync` reads it, so its branch was unreachable and would have broken the
  100% branch coverage criterion. BL-2216's `git diff HEAD <stash>` brings it back.
- A violation is acted on only between writes. One that arrives while a data frame, a `PONG` or an
  echo is stalled is left to the idle timeout or maximum duration until BL-2216 reads during data
  frames.
- Tests: took the stash's tests less those BL-2216 owns (and the `if` only the removed `false`
  DataRow used), and added `Close1009_WrittenJustInTime_IsFollowedByTheLingeringClose`, which pins
  that a `CLOSE` written in time is still lingered on. `ControlledClientConnection.Reset` has no
  caller until BL-2216.
- Verified: build `-warnaserror` clean, `dotnet format --verify-no-changes` passes, fast tests
  31209 passed, 0 failed, 3 skipped; `Surl.Protocol.Ws.UnitLibrary` 100% line and branch.

## Log

- 2026-11-28: Created.
- 2026-11-28: Split from BL-2193 (timed out at the run's time limit); reuses the stash "darkfactory BL-2193 20261128-164916".
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. The ws and wss server gives up on a CLOSE 1009 and its completion of writes one second after the violation, with no abort and no linger
