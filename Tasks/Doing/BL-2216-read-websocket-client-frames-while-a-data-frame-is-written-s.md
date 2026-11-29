---
id: BL-2216
title: Read WebSocket client frames while a data frame is written so a CLOSE 1009 deadline covers it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2215]
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2216 — Read WebSocket client frames while a data frame is written so a CLOSE 1009 deadline covers it

## Goal

While a data frame of a file or listing is being written, the `ws` and `wss` server reads and answers client frames up to the first `PING`. A frame or message past `--max-message` that arrives during a stalled data frame therefore starts BL-2215's one-second `CLOSE` 1009 deadline. That one deadline covers the data frame queued ahead, the `CLOSE` and the completion of writes.

## Context

Split from BL-2193, whose run finished and verified all of this and then timed out before committing. BL-2215 lands the deadline for the `CLOSE` itself. This task adds the rest of that run's work, which sits in the stash named `darkfactory BL-2193 20261128-164916`. Find its index N with `git stash list` (match the message; the index shifts as other lanes stash). ADR-0006 section 5 and amendment 3: the deadline covers bytes queued ahead of the `CLOSE`.

Take from the stash once BL-2215 is on this branch (lanes may not run git checkout or git stash). The diff from `HEAD` to the stash's tree is this task's remainder:

- `git diff HEAD "stash@{N}" -- Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WebSocketExchange.cs Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WsProtocolServer.cs Protocols/Http/Surl.Protocol.Ws.UnitLibrary/CLAUDE.md | git apply`. This adds `TryWriteDataFrameAsync`, `AnswerFramesReadDuringAsync`, `SendMessageAsync`'s use of them and the matching remarks and CLAUDE.md sentences. If a file changed on master since, apply its hunks by hand.
- Untracked tests: `git show "stash@{N}^3:Protocols/Http/Surl.Protocol.Ws.UnitTests/WsMessageTooBigDeadlineTests.cs" > Protocols/Http/Surl.Protocol.Ws.UnitTests/WsMessageTooBigDeadlineTests.cs`. This restores the tests BL-2215 left out, which are named in its Context. Keep any change BL-2215 made to the tests it kept.

The stash's run notes: a `CLOSE` or a protocol error read during a data frame now decides the close sooner than before, even on the last data frame. Reading on also means a peer still sending bytes is not idle (ADR-0006 section 1), and `--max-time` still ends it. No frame is read while a `PONG` or an echo is written, or behind a `PING` during a stalled data frame. A violation there is left to the idle timeout or maximum duration, because reading there would change the order ADR-0071 answers frames in. Record that in Notes.

Stand-in: a test whose client stops reading mid-file sees the exchange end at the deadline. There is nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] `WsMessageTooBigDeadlineTests.DataFrameQueuedAheadOfTheClose_NeverWritten_IsGivenUpAfterOneSecond` (frame and reassembled message) shows the exchange ends once one second has passed on a `ManualTimeProvider`, and not before, when the write that never completes is a data frame queued ahead of the `CLOSE`, without an abort and with the deadline note. `OneDeadline_CoversTheDataFrameQueuedAhead_AndTheClose` and the data-frame row of `LimitCancellation_WhileTheClose1009IsDue_GivesItUp_WithNo1001` pass too.
- [ ] `DataFrameAndClose_WrittenInTime_AreFollowedByTheLingeringClose`, `Ping_WhileADataFrameIsWritten_IsAnsweredOnceItIsWritten` and `ConnectionReset_WhileADataFrameIsWritten_IsNotedOnceTheWriteEnds` pass, and the existing close and echo tests still send the same bytes as before.
- [ ] `dotnet build Protocols/Http/Surl.Protocol.Ws.UnitTests -warnaserror` is clean, `Surl.Protocol.Ws.UnitLibrary` stays at 100% line and branch coverage, and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- From BL-2215 (2026-11-28): it left out `gaveUpWriting` (unreachable without this task), so this
  task needs it back; the stash diff above adds it. Its test
  `Close1009_WrittenJustInTime_IsFollowedByTheLingeringClose` is not in the stash: keep it when
  restoring the test file, and restore the `if (!echoesMessages)` wait in
  `LimitCancellation_WhileTheClose1009IsDue_GivesItUp_WithNo1001` with the `false` DataRow. The
  library's `CLAUDE.md` and remarks now say a violation is acted on only between writes; make them
  true of this task's reading. If `git stash list` is denied, `git log -g refs/stash` finds the
  stash read-only.

## Log

- 2026-11-28: Created.
- 2026-11-28: Split from BL-2193 (timed out at the run's time limit); reuses the stash "darkfactory BL-2193 20261128-164916".
- 2026-11-28: Backlog -> Doing.
