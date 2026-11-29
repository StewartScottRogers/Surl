---
id: BL-2211
title: Write the 552 of an over-limit FTP upload within one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2210]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-29
---
# BL-2211 — Write the 552 of an over-limit FTP upload within one second

## Goal

The `552` of an FTP upload refused as too large is written within one second, or the exchange ends and the control connection is closed without a reset; after a `552` written in time the control connection stays open for the next command.

## Context

Second half of BL-2204, split after its run timed out; ADR-0052 Amendment 1 (BL-2187) decides it under ADR-0006 section 5 - read it first. BL-2210 closes the data connection before the `552`; this task bounds the `552` write. Today it is written on `ExchangeContext.CancellationToken` alone. Order stays: data connection closed, then `552`; the second starts when the `552` write starts, as `FtpProtocolServer.WriteLimitReplyAsync` times the other limit replies (ADR-0059), except that the control connection stays open after a written `552` and writes are not completed. Stand-in: the same deadline holds under an `out-of-space` fault rule, since both causes take the same path.

**Reuse the timed-out run's work.** The stash named `darkfactory BL-2204 20261128-164916` (find N with `git stash list`; it has no untracked files) holds it:
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpProtocolServer.cs`: take it whole with `git diff "stash@{N}^" "stash@{N}" -- Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpProtocolServer.cs | git apply`. It extracts `TryWriteWithinLimitReplyDeadlineAsync` from `WriteLimitReplyAsync` and documents the uploads-past-a-limit paragraph.
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs`: BL-2210 applied this file without its deadline part. Read the stash's version (`git show "stash@{N}:Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs"`) and copy in by hand `ReplyToALimitAsync`, its call (`reply == UploadTooLarge ? await ReplyToALimitAsync(reply) : await ReplyAsync(reply)`), the `<returns>` text on `AnswerAsync`, and the class remarks' sentence on the 552's deadline.
- `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpUploadTests.cs`: copy the two tests `Stor_AfterA552WrittenInTime_AnswersTheNextCommand` and `Stor_552NotTakenWithinTheWriteDeadline_EndsTheExchangeWithoutAbortingTheControlConnection` from `git show "stash@{N}:Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpUploadTests.cs"` (they use the existing `WriteStallingConnection`).

## Acceptance criteria

- [x] A test whose control connection never completes the `552` write shows the exchange ends once one second has passed on a fake `TimeProvider`, not before, with the control connection not aborted and a log note that the deadline passed.
- [x] A test shows that after a `552` written in time the next command on the control connection is answered.
- [x] The XML comments of `DataConnectionUploadStream`, `FtpCommandResponder` and `FtpProtocolServer` say when a data connection is reset and when closed, as the code does.
- [x] `dotnet build` is clean and the fast tests pass; `Surl.Protocol.Ftp.UnitLibrary` keeps 100% line and branch coverage.

## Notes

- The stash named under Context was not used: the harness denied `git stash list` in the lane, so the change was written from the task's description and ADR-0052 Amendment 1.
- Plan: `FtpProtocolServer.TryWriteWithinLimitReplyDeadlineAsync`, extracted from `WriteLimitReplyAsync`, times both; `FtpCommandResponder.ReplyToALimitAsync` writes the `552` through it and ends the session when it is not written. No byte changed, so nothing was measured; BL-2205 proves the exit code with pinned curl.
- Tests: `FtpUploadTests` `Stor_AfterA552WrittenInTime_AnswersTheNextCommand`, `Stor_552NotTakenWithinTheWriteDeadline_EndsTheExchangeWithoutAbortingTheControlConnection` (both causes), `Stor_ExchangeCancelledWhileThe552IsWritten_StillGetsItsSecond`, `Stor_ShutdownWhileThe552IsWritten_Throws`.
- Verified 2026-11-29: build 0 warnings, format clean, fast tests 31269 passed, 0 failed, 3 skipped (review fixes after that run touched only comments, the library `CLAUDE.md` and one FTP test; rebuilt, FTP tests 575 passed). `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ftp.UnitLibrary`: 0 failing members.
- Review: `code-reviewer` found no production defect; its test and comment findings are fixed. ADR-0052's two stale sentences are BL-2230 (BL-2158 holds `Documentation/Planning/Decisions`).

## Log

- 2026-11-28: Created.
- 2026-11-28: Split from BL-2204 after its run timed out; takes its last three acceptance criteria.
- 2026-11-28: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An over-limit FTP upload's 552 is written within one second; written, the session goes on, else the control connection closes without a reset.
